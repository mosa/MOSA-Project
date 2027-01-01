// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class OperandSplitTests
{
	[Theory]
	[InlineData(0UL)]
	[InlineData(1UL)]
	[InlineData(0x100000001UL)]
	[InlineData(0xFEDCBA9876543210UL)]
	[InlineData(ulong.MaxValue)]
	public void SplittingConstantsDoesNotModifySharedOperands(ulong value)
	{
		var operand = Operand.CreateConstant64(value);
		var low = Operand.CreateLow(operand);
		var high = Operand.CreateHigh(operand);

		Assert.Equal((uint)value, low.ConstantUnsigned32);
		Assert.Equal((uint)(value >> 32), high.ConstantUnsigned32);
		Assert.Null(operand.Low);
		Assert.Null(operand.High);
		Assert.Null(low.Parent);
		Assert.Null(high.Parent);
		Assert.Equal(low.ConstantUnsigned32, Operand.CreateLow(operand).ConstantUnsigned32);
		Assert.Equal(high.ConstantUnsigned32, Operand.CreateHigh(operand).ConstantUnsigned32);
	}

	[Fact]
	public void SplittingSharedConstantsInParallelDoesNotChangeTheirRelationships()
	{
		Operand[] operands = [Operand.Constant64_0, Operand.Constant64_1, Operand.CreateConstant64(0x100000001UL)];

		Parallel.For(0, 10000, i =>
		{
			var operand = operands[i % operands.Length];
			var low = Operand.CreateLow(operand);
			var high = Operand.CreateHigh(operand);

			Assert.Equal((uint)operand.ConstantUnsigned64, low.ConstantUnsigned32);
			Assert.Equal((uint)(operand.ConstantUnsigned64 >> 32), high.ConstantUnsigned32);
			Assert.Null(operand.Low);
			Assert.Null(operand.High);
			Assert.Null(low.Parent);
			Assert.Null(high.Parent);
		});
	}

	[Fact]
	public void SplittingVirtualRegistersRetainsParentChildRelationships()
	{
		var registers = new VirtualRegisters(true);
		var operand = registers.Allocate64();
		registers.SplitOperand(operand);
		var low = operand.Low;
		var high = operand.High;

		Assert.True(low.IsLow);
		Assert.True(high.IsHigh);
		Assert.Same(operand, low.Parent);
		Assert.Same(operand, high.Parent);

		registers.SplitOperand(operand);
		Assert.Same(low, operand.Low);
		Assert.Same(high, operand.High);
	}
}
