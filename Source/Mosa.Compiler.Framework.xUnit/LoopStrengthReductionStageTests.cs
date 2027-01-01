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
	public void MultipleBackedgesProduceIndependentUpdates()
	{
		var blocks = new BasicBlocks();
		var preheader = blocks.CreateBlock();
		var header = blocks.CreateBlock();
		var first = blocks.CreateBlock();
		var second = blocks.CreateBlock();
		var registers = new VirtualRegisters(true);
		preheader.NextBlocks.Add(header);
		header.PreviousBlocks.AddRange(new[] { preheader, first, second });
		header.NextBlocks.AddRange(new[] { first, second });
		first.PreviousBlocks.Add(header);
		second.PreviousBlocks.Add(header);
		first.NextBlocks.Add(header);
		second.NextBlocks.Add(header);
		var loop = new Loop(header, first);
		loop.AddBackEdge(second);
		loop.AddNode(header);
		loop.AddNode(first);
		loop.AddNode(second);

		var induction = registers.Allocate32();
		var next1 = registers.Allocate32();
		var next2 = registers.Allocate32();
		var phi = header.AfterFirst;
		phi.SetInstruction(IR.Phi32, induction, new List<Operand> { Operand.CreateConstant32(2), next1, next2 });
		phi.PhiBlocks = new List<BasicBlock> { preheader, first, second };
		first.AfterFirst.SetInstruction(IR.Add32, next1, induction, Operand.CreateConstant32(1));
		second.AfterFirst.SetInstruction(IR.Sub32, next2, induction, Operand.CreateConstant32(2));
		var context = new Context(phi);
		context.AppendInstruction(IR.MulSigned32, registers.Allocate32(), induction, Operand.CreateConstant32(3));
		var multiply = context.Node;

		var method = typeof(LoopStrengthReductionStage).GetMethod("ProcessLoop", BindingFlags.NonPublic | BindingFlags.Static);
		var count = (int)method.Invoke(null, new object[] { loop, registers, new SimpleFastDominance(blocks, preheader) });

		Assert.Equal(1, count);
		var derived = header.AfterFirst;
		Assert.Equal(new[] { preheader, first, second }, derived.PhiBlocks);
		Assert.Equal(6U, derived.Operand1.ConstantUnsigned32);
		Assert.Equal(3U, derived.Operand2.Definitions[0].Operand2.ConstantUnsigned32);
		Assert.Equal(unchecked((uint)-6), derived.GetOperand(2).Definitions[0].Operand2.ConstantUnsigned32);
		Assert.Same(derived.Result, multiply.Operand1);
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
	public void InvariantStartIsMultipliedInPreheader()
	{
		var fixture = new Fixture(true, 0, 2, 3);
		var start = fixture.Registers.Allocate32();
		fixture.Preheader.AfterFirst.SetInstruction(IR.Move32, start, Operand.CreateConstant32(17));
		fixture.Phi.Operand1 = start;

		Assert.Equal(1, fixture.Reduce());
		var derivedPhi = fixture.Header.AfterFirst;
		var initial = derivedPhi.Operand1.Definitions[0];
		Assert.Equal(IR.MulSigned32, initial.Instruction);
		Assert.Same(fixture.Preheader, initial.Block);
		Assert.Same(start, initial.Operand1);
		Assert.Equal(3U, initial.Operand2.ConstantUnsigned32);
		Assert.Equal(6U, derivedPhi.Operand2.Definitions[0].Operand2.ConstantUnsigned32);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void InvariantFactorIsMultipliedInPreheader(bool subtract)
	{
		var fixture = new Fixture(true, 4, 2, 3, subtract);
		var factor = fixture.Registers.Allocate32();
		fixture.Preheader.AfterFirst.SetInstruction(IR.Move32, factor, Operand.CreateConstant32(7));
		fixture.Multiply.Operand2 = factor;

		Assert.Equal(1, fixture.Reduce());
		var derivedPhi = fixture.Header.AfterFirst;
		var initial = derivedPhi.Operand1.Definitions[0];
		var update = derivedPhi.Operand2.Definitions[0];
		var delta = update.Operand2.Definitions[0];
		Assert.Equal(IR.MulSigned32, initial.Instruction);
		Assert.Equal(IR.MulSigned32, delta.Instruction);
		Assert.Same(fixture.Preheader, initial.Block);
		Assert.Same(fixture.Preheader, delta.Block);
		Assert.Same(factor, initial.Operand2);
		Assert.Same(factor, delta.Operand2);
		Assert.Equal(subtract ? IR.Sub32 : IR.Add32, update.Instruction);
	}

	[Fact]
	public void Invariant64BitStartAndFactorUseWrappingOperations()
	{
		var fixture = new Fixture(false, 0, long.MinValue, 3, subtract: true);
		var start = fixture.Registers.Allocate64();
		var factor = fixture.Registers.Allocate64();
		var context = fixture.Preheader.AfterFirst;
		context.SetInstruction(IR.Move64, start, Operand.CreateConstant64(long.MaxValue));
		var next = new Context(context);
		next.AppendInstruction(IR.Move64, factor, Operand.CreateConstant64(7));
		fixture.Phi.Operand1 = start;
		fixture.Multiply.Operand2 = factor;

		Assert.Equal(1, fixture.Reduce());
		var phi = fixture.Header.AfterFirst;
		var initial = phi.Operand1.Definitions[0];
		var update = phi.Operand2.Definitions[0];
		var delta = update.Operand2.Definitions[0];
		Assert.Equal(IR.Phi64, phi.Instruction);
		Assert.Equal(IR.MulSigned64, initial.Instruction);
		Assert.Same(start, initial.Operand1);
		Assert.Same(factor, initial.Operand2);
		Assert.Equal(IR.Sub64, update.Instruction);
		Assert.Equal(IR.MulSigned64, delta.Instruction);
		Assert.Equal(unchecked((ulong)long.MinValue), delta.Operand1.ConstantUnsigned64);
		Assert.Same(factor, delta.Operand2);
	}

	[Fact]
	public void LoopVariantFactorIsNotReduced()
	{
		var fixture = new Fixture(true, 0, 1, 3);
		var factor = fixture.Registers.Allocate32();
		var context = new Context(fixture.Multiply).InsertBefore();
		context.SetInstruction(IR.Add32, factor, fixture.Phi.Result, Operand.CreateConstant32(1));
		fixture.Multiply.Operand2 = factor;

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

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	public void AffineOffsetIsFoldedIntoRecurrence(bool subtract, bool reverse)
	{
		var fixture = new Fixture(true, 2, 1, 3);
		var context = new Context(fixture.Multiply);
		var product = fixture.Multiply.Result;
		var offset = Operand.CreateConstant32(5);
		context.AppendInstruction(subtract ? IR.Sub32 : IR.Add32, fixture.Registers.Allocate32(), reverse ? offset : product, reverse ? product : offset);
		var affine = context.Node;

		Assert.Equal(1, fixture.Reduce());
		Assert.True(fixture.Multiply.IsNop);
		Assert.Equal(IR.Move32, affine.Instruction);
		Assert.Same(fixture.Header.AfterFirst.Result, affine.Operand1);
		Assert.Equal(subtract ? 1U : 11U, fixture.Header.AfterFirst.Operand1.ConstantUnsigned32);
		Assert.Equal(3U, fixture.Header.AfterFirst.Operand2.Definitions[0].Operand2.ConstantUnsigned32);
	}

	[Fact]
	public void InvariantAffineOffsetIsComputedInPreheader()
	{
		var fixture = new Fixture(true, 2, 1, 3);
		var offset = fixture.Registers.Allocate32();
		fixture.Preheader.AfterFirst.SetInstruction(IR.Move32, offset, Operand.CreateConstant32(9));
		var context = new Context(fixture.Multiply);
		context.AppendInstruction(IR.Add32, fixture.Registers.Allocate32(), fixture.Multiply.Result, offset);
		var affine = context.Node;

		Assert.Equal(1, fixture.Reduce());
		var initial = fixture.Header.AfterFirst.Operand1.Definitions[0];
		Assert.Equal(IR.Add32, initial.Instruction);
		Assert.Same(fixture.Preheader, initial.Block);
		Assert.Equal(6U, initial.Operand1.ConstantUnsigned32);
		Assert.Same(offset, initial.Operand2);
		Assert.Equal(IR.Move32, affine.Instruction);
	}

	[Theory]
	[InlineData(true, false)]
	[InlineData(true, true)]
	[InlineData(false, false)]
	[InlineData(false, true)]
	public void AffineRecurrenceWrapsAtOperandWidth(bool is32, bool subtract)
	{
		var start = is32 ? int.MaxValue : long.MaxValue;
		var fixture = new Fixture(is32, start, 2, 3);
		var offset = is32 ? Operand.CreateConstant32(17) : Operand.CreateConstant64(17);
		var context = new Context(fixture.Multiply);
		context.AppendInstruction(subtract ? (is32 ? IR.Sub32 : IR.Sub64) : (is32 ? IR.Add32 : IR.Add64),
			is32 ? fixture.Registers.Allocate32() : fixture.Registers.Allocate64(), fixture.Multiply.Result, offset);

		Assert.Equal(1, fixture.Reduce());
		var phi = fixture.Header.AfterFirst;
		var mask = is32 ? uint.MaxValue : ulong.MaxValue;
		var induction = (ulong)start;
		var derived = phi.Operand1.ConstantUnsigned64;
		var delta = phi.Operand2.Definitions[0].Operand2.ConstantUnsigned64;
		for (var iteration = 0; iteration < 20; iteration++)
		{
			var product = unchecked(induction * 3);
			var expected = subtract ? unchecked(product - 17) : unchecked(product + 17);
			Assert.Equal(expected & mask, derived);
			induction = unchecked(induction + 2) & mask;
			derived = unchecked(derived + delta) & mask;
		}
	}

	[Fact]
	public void LoopVariantOffsetKeepsOffsetInstruction()
	{
		var fixture = new Fixture(true, 2, 1, 3);
		var context = new Context(fixture.Multiply);
		context.AppendInstruction(IR.Add32, fixture.Registers.Allocate32(), fixture.Multiply.Result, fixture.Phi.Result);
		var affine = context.Node;

		Assert.Equal(1, fixture.Reduce());
		Assert.Equal(IR.Move32, fixture.Multiply.Instruction);
		Assert.Equal(IR.Add32, affine.Instruction);
		Assert.Same(fixture.Multiply.Result, affine.Operand1);
		Assert.Same(fixture.Phi.Result, affine.Operand2);
	}

	[Fact]
	public void SharedProductKeepsOffsetInstruction()
	{
		var fixture = new Fixture(true, 2, 1, 3);
		var context = new Context(fixture.Multiply);
		context.AppendInstruction(IR.Add32, fixture.Registers.Allocate32(), fixture.Multiply.Result, Operand.CreateConstant32(5));
		var affine = context.Node;
		context.AppendInstruction(IR.Move32, fixture.Registers.Allocate32(), fixture.Multiply.Result);

		Assert.Equal(1, fixture.Reduce());
		Assert.Equal(IR.Move32, fixture.Multiply.Instruction);
		Assert.Equal(IR.Add32, affine.Instruction);
		Assert.Same(fixture.Multiply.Result, affine.Operand1);
	}

	[Fact]
	public void ReverseSubtractionKeepsOffsetInstruction()
	{
		var fixture = new Fixture(true, 2, 1, 3);
		var context = new Context(fixture.Multiply);
		context.AppendInstruction(IR.Sub32, fixture.Registers.Allocate32(), Operand.CreateConstant32(5), fixture.Multiply.Result);
		var affine = context.Node;

		Assert.Equal(1, fixture.Reduce());
		Assert.Equal(IR.Move32, fixture.Multiply.Instruction);
		Assert.Equal(IR.Sub32, affine.Instruction);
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
