// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class BitFieldExtractionMatcherTests
{
	private sealed class Matcher : BaseTransform
	{
		public Matcher() : base(IR.And32, TransformType.Manual | TransformType.Optimization) { }

		public override bool Match(Context context, Transform transform) => throw new NotSupportedException();
		public override void Transform(Context context, Transform transform) => throw new NotSupportedException();

		public static bool TryMatch(Context context, BaseInstruction shift, BaseInstruction alternate, bool is32Bit, out Operand value, out Operand count, out int length)
			=> TryMatchBitFieldExtraction(context, shift, alternate, is32Bit, out value, out count, out length);
	}

	[Theory]
	[InlineData(true, false, false, 0xFFUL, 8)]
	[InlineData(true, true, true, 0xFFFFFFFFUL, 32)]
	[InlineData(false, false, true, 0xFFFFUL, 16)]
	[InlineData(false, true, false, ulong.MaxValue, 64)]
	public void MatchesBothOrdersWidthsAndShiftInstructions(bool is32Bit, bool reversed, bool alternate, ulong mask, int expectedLength)
	{
		var registers = new VirtualRegisters(is32Bit);
		var value = is32Bit ? registers.Allocate32() : registers.Allocate64();
		var shifted = is32Bit ? registers.Allocate32() : registers.Allocate64();
		var count = registers.Allocate32();
		var maskOperand = is32Bit ? Operand.CreateConstant32((uint)mask) : Operand.CreateConstant64(mask);
		var shift = is32Bit ? IR.ShiftRight32 : IR.ShiftRight64;
		var otherShift = is32Bit ? IR.ArithShiftRight32 : IR.ArithShiftRight64;
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(alternate ? otherShift : shift, shifted, value, count);
		context.AppendInstruction(is32Bit ? IR.And32 : IR.And64, is32Bit ? registers.Allocate32() : registers.Allocate64(), reversed ? maskOperand : shifted, reversed ? shifted : maskOperand);

		Assert.True(Matcher.TryMatch(context, shift, otherShift, is32Bit, out var actualValue, out var actualCount, out var length));
		Assert.Same(value, actualValue);
		Assert.Same(count, actualCount);
		Assert.Equal(expectedLength, length);
	}

	[Theory]
	[InlineData(0u)]
	[InlineData(0x55u)]
	[InlineData(0xFFFFFFFEu)]
	public void RejectsZeroAndNoncontiguousMasks(uint mask)
	{
		var registers = new VirtualRegisters(true);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var shifted = registers.Allocate32();
		context.SetInstruction(IR.ShiftRight32, shifted, registers.Allocate32(), Operand.Constant32_1);
		context.AppendInstruction(IR.And32, registers.Allocate32(), shifted, Operand.CreateConstant32(mask));

		Assert.False(Matcher.TryMatch(context, IR.ShiftRight32, null, true, out var value, out var count, out var length));
		Assert.Null(value);
		Assert.Null(count);
		Assert.Equal(0, length);
	}

	[Fact]
	public void RejectsWrongShiftAndFloatingPointMask()
	{
		var registers = new VirtualRegisters(true);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var shifted = registers.Allocate32();
		context.SetInstruction(IR.ShiftLeft32, shifted, registers.Allocate32(), Operand.Constant32_1);
		context.AppendInstruction(IR.And32, registers.Allocate32(), shifted, Operand.CreateConstant32(255));
		Assert.False(Matcher.TryMatch(context, IR.ShiftRight32, null, true, out _, out _, out _));

		context.SetInstruction(IR.And32, registers.Allocate32(), shifted, Operand.ConstantR4_1);
		Assert.False(Matcher.TryMatch(context, IR.ShiftLeft32, null, true, out _, out _, out _));
	}

	[Fact]
	public void RejectsShiftedRegisterWithMultipleDefinitions()
	{
		var registers = new VirtualRegisters(true);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var shifted = registers.Allocate32();
		context.SetInstruction(IR.ShiftRight32, shifted, registers.Allocate32(), Operand.Constant32_1);
		context.AppendInstruction(IR.ShiftRight32, shifted, registers.Allocate32(), Operand.Constant32_1);
		context.AppendInstruction(IR.And32, registers.Allocate32(), shifted, Operand.CreateConstant32(255));
		Assert.False(Matcher.TryMatch(context, IR.ShiftRight32, null, true, out _, out _, out _));
	}
}
