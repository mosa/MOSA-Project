// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Transforms.Optimizations.Manual.StrengthReduction;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class RemMagicNumberTests
{
	[Theory]
	[InlineData(0, 10)]
	[InlineData(0, 7)]
	[InlineData(1, 3)]
	[InlineData(1, 10)]
	[InlineData(1, 7)]
	[InlineData(1, -5)]
	[InlineData(1, -7)]
	[InlineData(2, 10)]
	[InlineData(2, 7)]
	[InlineData(2, 100)]
	public void ReusesExistingMagicSequence(int kind, int divisor)
	{
		var (division, remainder, transform, dividend, quotient, result) = MakePair(kind, divisor, divisor);
		var divideRule = Division(kind);
		if (kind != 2)
			Assert.True(divideRule.Match(division, transform));
		divideRule.Transform(division, transform);
		var remainderRule = Remainder(kind);
		var remainderNode = remainder.Node;
		var originalDivisor = remainderNode.Operand2;

		Assert.True(remainderRule.Match(remainder, transform));
		remainderRule.Transform(remainder, transform);

		Assert.Same(kind == 1 ? IR.MulSigned32 : kind == 2 ? IR.MulUnsigned64 : IR.MulUnsigned32, remainderNode.Instruction);
		Assert.Same(quotient, remainderNode.Operand1);
		Assert.Same(originalDivisor, remainderNode.Operand2);
		Assert.Same(kind == 2 ? IR.Sub64 : IR.Sub32, remainderNode.Next.Instruction);
		Assert.Same(dividend, remainderNode.Next.Operand1);
		Assert.Same(remainderNode.Result, remainderNode.Next.Operand2);
		Assert.Same(result, remainderNode.Next.Result);
		Assert.Equal(1, Instructions(division.Block).Count(node => node.Instruction == (kind == 2 ? IR.MulHu64 : IR.MulHu32)));
		Assert.DoesNotContain(Instructions(division.Block), node => node.Instruction == IR.DivSigned32 || node.Instruction == IR.DivUnsigned32 || node.Instruction == IR.DivUnsigned64 || node.Instruction == IR.RemSigned32 || node.Instruction == IR.RemUnsigned32 || node.Instruction == IR.RemUnsigned64);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void RejectsDifferentDivisorAndCorruptedShift(int kind)
	{
		var (division, remainder, transform, _, _, _) = MakePair(kind, 10, 11);
		Division(kind).Transform(division, transform);
		Assert.False(Remainder(kind).Match(remainder, transform));

		var pair = MakePair(kind, 10, 10);
		Division(kind).Transform(pair.division, pair.transform);
		var shift = Instructions(pair.division.Block).First(node => node.Instruction == (kind == 2 ? IR.ShiftRight64 : IR.ShiftRight32));
		shift.Operand2 = Operand.CreateConstant32(29);
		Assert.False(Remainder(kind).Match(pair.remainder, pair.transform));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void RejectsLoneRemainderWhenFallbackIsUnavailable(int kind)
	{
		var pair = MakePair(kind, 10, 10);
		Assert.False(Remainder(kind).Match(pair.remainder, pair.transform));
	}

	[Theory]
	[InlineData(0, 0)]
	[InlineData(0, 1)]
	[InlineData(0, 2)]
	[InlineData(0, 8)]
	[InlineData(1, -2147483648)]
	[InlineData(1, -8)]
	[InlineData(1, -2)]
	[InlineData(1, 0)]
	[InlineData(1, 2)]
	[InlineData(1, 8)]
	[InlineData(2, 0)]
	[InlineData(2, 2)]
	[InlineData(2, 8)]
	public void RejectsExcludedDivisors(int kind, int divisor)
	{
		var pair = MakePair(kind, 10, divisor);

		Assert.False(Remainder(kind).Match(pair.remainder, pair.transform));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void RejectsMalformedOperandChain(int kind)
	{
		var pair = MakePair(kind, 10, 10);
		Division(kind).Transform(pair.division, pair.transform);
		var last = Instructions(pair.division.Block).First(node => node.Result == pair.quotient);
		last.Operand1 = pair.dividend;

		Assert.False(Remainder(kind).Match(pair.remainder, pair.transform));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void RejectsPhiInQuotientSequence(int kind)
	{
		var pair = MakePair(kind, 10, 10);
		Division(kind).Transform(pair.division, pair.transform);
		var shift = Instructions(pair.division.Block).First(node => node.Instruction == (kind == 2 ? IR.ShiftRight64 : IR.ShiftRight32));
		var input = shift.Operand1;
		var phiResult = kind == 2 ? pair.transform.VirtualRegisters.Allocate64() : pair.transform.VirtualRegisters.Allocate32();
		new Context(shift).InsertBefore().SetInstruction(kind == 2 ? IR.Phi64 : IR.Phi32, phiResult, input, input);
		shift.Operand1 = phiResult;

		Assert.False(Remainder(kind).Match(pair.remainder, pair.transform));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void RejectsUnexpectedOpcode(int kind)
	{
		var pair = MakePair(kind, 10, 10);
		Division(kind).Transform(pair.division, pair.transform);
		var shift = Instructions(pair.division.Block).First(node => node.Instruction == (kind == 2 ? IR.ShiftRight64 : IR.ShiftRight32));
		new Context(shift).SetInstruction(kind == 2 ? IR.ArithShiftRight64 : IR.ArithShiftRight32, shift.Result, shift.Operand1, shift.Operand2);

		Assert.False(Remainder(kind).Match(pair.remainder, pair.transform));
	}

	[Theory]
	[InlineData(0, true)]
	[InlineData(0, false)]
	[InlineData(1, true)]
	[InlineData(1, false)]
	[InlineData(2, true)]
	[InlineData(2, false)]
	public void RequiresDominatingQuotientBlock(int kind, bool dominates)
	{
		var blocks = new BasicBlocks();
		var entry = blocks.CreatePrologueBlock();
		var producer = blocks.CreateBlock();
		var consumer = blocks.CreateBlock();
		var registers = new VirtualRegisters(true);
		var dividend = kind == 2 ? registers.Allocate64() : registers.Allocate32();
		var quotient = kind == 2 ? registers.Allocate64() : registers.Allocate32();
		var entryContext = new Context(entry.AfterFirst);
		entryContext.SetInstruction(kind == 2 ? IR.Load64 : IR.Load32, dividend, registers.Allocate32(), Operand.Constant32_0);
		if (!dominates)
			entryContext.AppendInstruction(IR.Branch32, ConditionCode.Equal, null, Operand.Constant32_1, Operand.Constant32_0, consumer);
		entryContext.AppendInstruction(IR.Jmp, producer);
		var constant = kind == 2 ? Operand.CreateConstant64(10) : Operand.CreateConstant32(10);
		var division = new Context(producer.AfterFirst);
		division.SetInstruction(kind == 0 ? IR.DivUnsigned32 : kind == 1 ? IR.DivSigned32 : IR.DivUnsigned64, quotient, dividend, constant);
		var transform = new Transform { BasicBlocks = blocks };
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		Division(kind).Transform(division, transform);
		division.AppendInstruction(IR.Jmp, consumer);
		var remainder = new Context(consumer.AfterFirst);
		remainder.SetInstruction(kind == 0 ? IR.RemUnsigned32 : kind == 1 ? IR.RemSigned32 : IR.RemUnsigned64, kind == 2 ? registers.Allocate64() : registers.Allocate32(), dividend, constant);

		Assert.Equal(dominates, Remainder(kind).Match(remainder, transform));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void RejectsProducerBypassedByAnotherEntry(int kind)
	{
		var pair = MakePair(kind, 10, 10);
		var blocks = pair.transform.BasicBlocks;
		var consumer = blocks.CreateBlock();
		var otherEntry = blocks.CreateBlock();
		blocks.AddHeadBlock(otherEntry);
		var remainderNode = pair.remainder.Node;
		var result = remainderNode.Result;
		var dividend = remainderNode.Operand1;
		var divisor = remainderNode.Operand2;
		remainderNode.SetInstruction(IR.Jmp, consumer);
		new Context(otherEntry.AfterFirst).SetInstruction(IR.Jmp, consumer);
		var remainder = new Context(consumer.AfterFirst);
		remainder.SetInstruction(kind == 0 ? IR.RemUnsigned32 : kind == 1 ? IR.RemSigned32 : IR.RemUnsigned64, result, dividend, divisor);
		Division(kind).Transform(pair.division, pair.transform);

		Assert.False(Remainder(kind).Match(remainder, pair.transform));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void RejectsSequenceAfterRemainder(int kind)
	{
		var pair = MakePair(kind, 10, 10);
		var divisionNode = pair.division.Node;
		var remainderNode = pair.remainder.Node;
		divisionNode.SetInstruction(remainderNode.Instruction, remainderNode.Result, remainderNode.Operand1, remainderNode.Operand2);
		remainderNode.SetInstruction(kind == 0 ? IR.DivUnsigned32 : kind == 1 ? IR.DivSigned32 : IR.DivUnsigned64, pair.quotient, pair.dividend, kind == 2 ? Operand.CreateConstant64(10) : Operand.CreateConstant32(10));
		var laterDivision = new Context(remainderNode);
		Division(kind).Transform(laterDivision, pair.transform);

		Assert.False(Remainder(kind).Match(new Context(divisionNode), pair.transform));
	}

	private static BaseTransform Division(int kind) => kind switch { 0 => DivUnsignedMagicNumber32.Instance, 1 => DivSignedMagicNumber32.Instance, _ => DivUnsignedMagicNumber64.Instance };
	private static BaseTransform Remainder(int kind) => kind switch { 0 => RemUnsignedMagicNumber32.Instance, 1 => RemSignedMagicNumber32.Instance, _ => RemUnsignedMagicNumber64.Instance };

	private static (Context division, Context remainder, Transform transform, Operand dividend, Operand quotient, Operand result) MakePair(int kind, int divisor, int remainderDivisor)
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreatePrologueBlock();
		var registers = new VirtualRegisters(true);
		var dividend = kind == 2 ? registers.Allocate64() : registers.Allocate32();
		var quotient = kind == 2 ? registers.Allocate64() : registers.Allocate32();
		var result = kind == 2 ? registers.Allocate64() : registers.Allocate32();
		var context = new Context(block.AfterFirst);
		context.SetInstruction(kind == 2 ? IR.Load64 : IR.Load32, dividend, registers.Allocate32(), Operand.Constant32_0);
		var constant = kind == 2 ? Operand.CreateConstant64((ulong)divisor) : Operand.CreateConstant32(divisor);
		context.AppendInstruction(kind == 0 ? IR.DivUnsigned32 : kind == 1 ? IR.DivSigned32 : IR.DivUnsigned64, quotient, dividend, constant);
		var division = new Context(context.Node);
		constant = kind == 2 ? Operand.CreateConstant64((ulong)remainderDivisor) : Operand.CreateConstant32(remainderDivisor);
		context.AppendInstruction(kind == 0 ? IR.RemUnsigned32 : kind == 1 ? IR.RemSigned32 : IR.RemUnsigned64, result, dividend, constant);
		var remainder = new Context(context.Node);
		var transform = new Transform { BasicBlocks = blocks };
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		return (division, remainder, transform, dividend, quotient, result);
	}

	private static IEnumerable<Node> Instructions(BasicBlock block)
	{
		for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
			yield return node;
	}
}
