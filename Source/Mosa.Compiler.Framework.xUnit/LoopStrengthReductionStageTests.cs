// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework.Analysis;
using Mosa.Compiler.Framework.Stages;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class LoopStrengthReductionStageTests
{
	[Theory]
	[InlineData(true, false, false, 2147483647L, 2L, 3L)]
	[InlineData(true, true, true, -2147483648L, 3L, -7L)]
	[InlineData(false, false, true, long.MaxValue, 2L, 3L)]
	[InlineData(false, true, false, long.MinValue, -3L, 7L)]
	public void ReductionCreatesEquivalentWrappingRecurrence(bool is32, bool subtract, bool swap, long start, long step, long factor)
	{
		var fixture = new Fixture(is32, start, step, factor, subtract, swap);
		Assert.Equal(1, fixture.Reduce());

		var phi = fixture.Header.AfterFirst;
		Assert.Equal(is32 ? IR.Phi32 : IR.Phi64, phi.Instruction);
		Assert.Equal(new[] { fixture.Preheader, fixture.Backedge }, phi.PhiBlocks);
		Assert.Equal(is32 ? IR.Move32 : IR.Move64, fixture.Multiply.Instruction);
		Assert.Same(phi.Result, fixture.Multiply.Operand1);
		var update = phi.Operand2.Definitions[0];
		Assert.Equal(is32 ? IR.Add32 : IR.Add64, update.Instruction);
		Assert.Same(fixture.Backedge, update.Block);
		Assert.Same(phi.Result, update.Operand1);
		Assert.True(phi.Result.IsDefinedOnce);
		Assert.True(phi.Operand2.IsDefinedOnce);

		var mask = is32 ? uint.MaxValue : ulong.MaxValue;
		var induction = unchecked((ulong)start) & mask;
		var derived = phi.Operand1.ConstantUnsigned64;
		for (var iteration = 0; iteration < 20; iteration++)
		{
			Assert.Equal(unchecked(induction * (ulong)factor) & mask, derived);
			induction = (subtract ? unchecked(induction - (ulong)step) : unchecked(induction + (ulong)step)) & mask;
			derived = unchecked(derived + update.Operand2.ConstantUnsigned64) & mask;
		}
	}

	[Fact]
	public void ConditionalMultiplyIsNotReduced()
	{
		var fixture = new Fixture(true, 0, 1, 3, conditional: true);
		Assert.Equal(0, fixture.Reduce());
		Assert.Equal(IR.MulSigned32, fixture.Multiply.Instruction);
	}

	[Theory]
	[InlineData(0L)]
	[InlineData(1L)]
	[InlineData(-1L)]
	[InlineData(8L)]
	public void CheapMultipliersAreNotReduced(long factor)
	{
		var fixture = new Fixture(true, 0, 1, factor);
		Assert.Equal(0, fixture.Reduce());
		Assert.Equal(IR.MulSigned32, fixture.Multiply.Instruction);
	}

	[Fact]
	public void MultipleBackedgesAreNotReduced()
	{
		var fixture = new Fixture(true, 0, 1, 3);
		fixture.Loop.AddBackEdge(fixture.Header);
		Assert.Equal(0, fixture.Reduce());
		Assert.Equal(IR.MulSigned32, fixture.Multiply.Instruction);
	}

	[Fact]
	public void NonConstantStartIsNotReduced()
	{
		var fixture = new Fixture(true, 0, 1, 3);
		fixture.Phi.Operand1 = fixture.Registers.Allocate32();
		Assert.Equal(0, fixture.Reduce());
		Assert.Equal(IR.MulSigned32, fixture.Multiply.Instruction);
	}

	[Fact]
	public void ReversedPhiPredecessorsAreHandled()
	{
		var fixture = new Fixture(true, 5, 2, 3);
		var start = fixture.Phi.Operand1;
		var next = fixture.Phi.Operand2;
		fixture.Phi.Operand1 = next;
		fixture.Phi.Operand2 = start;
		fixture.Phi.PhiBlocks = new List<BasicBlock> { fixture.Backedge, fixture.Preheader };
		Assert.Equal(1, fixture.Reduce());
		Assert.Equal(15UL, fixture.Header.AfterFirst.Operand1.ConstantUnsigned64);
		Assert.Equal(6UL, fixture.Header.AfterFirst.Operand2.Definitions[0].Operand2.ConstantUnsigned64);
	}

	[Fact]
	public void RepeatedMultiplicationsShareOneRecurrence()
	{
		var fixture = new Fixture(true, 2, 1, 3);
		var context = new Context(fixture.Multiply);
		context.AppendInstruction(IR.MulUnsigned32, fixture.Registers.Allocate32(), Operand.CreateConstant32(3), fixture.Phi.Result);
		var second = context.Node;
		Assert.Equal(2, fixture.Reduce());
		Assert.Same(fixture.Multiply.Operand1, second.Operand1);
		Assert.Same(fixture.Phi, fixture.Header.AfterFirst.Next);
		Assert.Same(fixture.Header.AfterFirst.Operand2.Definitions[0], fixture.Backedge.BeforeLast);
	}

	[Fact]
	public void NonConstantStepIsNotReduced()
	{
		var fixture = new Fixture(true, 0, 1, 3);
		fixture.Backedge.AfterFirst.Operand2 = fixture.Registers.Allocate32();
		Assert.Equal(0, fixture.Reduce());
		Assert.Equal(IR.MulSigned32, fixture.Multiply.Instruction);
	}

	[Fact]
	public void CommutedIncrementIsReduced()
	{
		var fixture = new Fixture(true, 4, 2, 3);
		var update = fixture.Backedge.AfterFirst;
		update.SetInstruction(IR.Add32, update.Result, Operand.CreateConstant32(2), fixture.Phi.Result);
		Assert.Equal(1, fixture.Reduce());
		Assert.Equal(12UL, fixture.Header.AfterFirst.Operand1.ConstantUnsigned64);
		Assert.Equal(6UL, fixture.Header.AfterFirst.Operand2.Definitions[0].Operand2.ConstantUnsigned64);
	}

	[Fact]
	public void UpdateNotDominatingBackedgeIsNotReduced()
	{
		var fixture = new Fixture(true, 0, 1, 3, conditional: true);
		var next = fixture.Phi.Operand2;
		fixture.Backedge.AfterFirst.SetNop();
		var context = new Context(fixture.Multiply);
		context.AppendInstruction(IR.Add32, next, fixture.Phi.Result, Operand.CreateConstant32(1));
		Assert.Equal(0, fixture.Reduce());
		Assert.Equal(IR.MulSigned32, fixture.Multiply.Instruction);
	}

	[Fact]
	public void DifferentFactorsCreateSeparateRecurrences()
	{
		var fixture = new Fixture(true, 2, 1, 3);
		var context = new Context(fixture.Multiply);
		context.AppendInstruction(IR.MulUnsigned32, fixture.Registers.Allocate32(), fixture.Phi.Result, Operand.CreateConstant32(5));
		var second = context.Node;
		Assert.Equal(2, fixture.Reduce());
		Assert.NotSame(fixture.Multiply.Operand1, second.Operand1);
		Assert.Equal(6UL, fixture.Multiply.Operand1.Definitions[0].Operand1.ConstantUnsigned64);
		Assert.Equal(10UL, second.Operand1.Definitions[0].Operand1.ConstantUnsigned64);
	}

	[Fact]
	public void BackedgeWithMultipleSuccessorsIsNotReduced()
	{
		var fixture = new Fixture(true, 0, 1, 3);
		fixture.Backedge.NextBlocks.Add(fixture.Preheader);
		Assert.Equal(0, fixture.Reduce());
		Assert.Equal(IR.MulSigned32, fixture.Multiply.Instruction);
	}

	private sealed class Fixture
	{
		private readonly BasicBlocks blocks = new();
		public readonly VirtualRegisters Registers;
		public readonly BasicBlock Preheader;
		public readonly BasicBlock Header;
		public readonly BasicBlock Backedge;
		public readonly Loop Loop;
		public readonly Node Phi;
		public readonly Node Multiply;

		public Fixture(bool is32, long start, long step, long factor, bool subtract = false, bool swap = false, bool conditional = false)
		{
			Registers = new VirtualRegisters(is32);
			Preheader = blocks.CreateBlock();
			Header = blocks.CreateBlock();
			var body = conditional ? blocks.CreateBlock() : Header;
			Backedge = blocks.CreateBlock();
			var exit = blocks.CreateBlock();
			Connect(Preheader, Header);
			Connect(Header, Backedge);
			Connect(Header, exit);
			if (conditional)
			{
				Connect(Header, body);
				Connect(body, Backedge);
			}
			Connect(Backedge, Header);
			Loop = new Loop(Header, Backedge);
			Loop.AddNode(Header);
			if (conditional)
				Loop.AddNode(body);
			Loop.AddNode(Backedge);

			var induction = is32 ? Registers.Allocate32() : Registers.Allocate64();
			var next = is32 ? Registers.Allocate32() : Registers.Allocate64();
			var product = is32 ? Registers.Allocate32() : Registers.Allocate64();
			Operand Constant(long value) => is32 ? Operand.CreateConstant32(value) : Operand.CreateConstant64(value);
			Phi = Header.AfterFirst;
			Phi.SetInstruction(is32 ? IR.Phi32 : IR.Phi64, induction, Constant(start), next);
			Phi.PhiBlocks = new List<BasicBlock> { Preheader, Backedge };
			var context = conditional ? new Context(body) : new Context(Phi);
			context.AppendInstruction(is32 ? IR.MulSigned32 : IR.MulUnsigned64, product, swap ? Constant(factor) : induction, swap ? induction : Constant(factor));
			Multiply = context.Node;
			Backedge.AfterFirst.SetInstruction(subtract ? (is32 ? IR.Sub32 : IR.Sub64) : (is32 ? IR.Add32 : IR.Add64), next, induction, Constant(step));
		}

		public int Reduce()
		{
			var dominance = new SimpleFastDominance(blocks, Preheader);
			var method = typeof(LoopStrengthReductionStage).GetMethod("ProcessLoop", BindingFlags.NonPublic | BindingFlags.Static);
			return (int)method.Invoke(null, new object[] { Loop, Registers, dominance });
		}

		private static void Connect(BasicBlock from, BasicBlock to)
		{
			from.NextBlocks.Add(to);
			to.PreviousBlocks.Add(from);
		}
	}
}
