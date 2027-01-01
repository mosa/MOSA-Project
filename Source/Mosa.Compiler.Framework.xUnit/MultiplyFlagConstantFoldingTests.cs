// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Transforms.Optimizations.Manual.ConstantFolding;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class MultiplyFlagConstantFoldingTests
{
	[Theory]
	[InlineData(false, 7u, 6u, 42u, 0u)]
	[InlineData(false, uint.MaxValue, 2u, unchecked(0xFFFFFFFEu), 1u)]
	[InlineData(true, 7ul, 6ul, 42ul, 0ul)]
	[InlineData(true, ulong.MaxValue, 2ul, unchecked(0xFFFFFFFFFFFFFFFEul), 1ul)]
	public void UnsignedCarryFoldingMatchesProduct(bool wide, ulong left, ulong right, ulong product, ulong carry)
	{
		var context = Create(wide, wide ? IR.MulCarryOut64 : IR.MulCarryOut32, left, right);
		BaseTransform folding = wide ? MulCarryOut64.Instance : MulCarryOut32.Instance;
		var flag = context.Result2;
		Assert.True(folding.Match(context, null));
		folding.Transform(context, null);
		AssertFlag(context, flag, wide, product, carry);
	}

	[Theory]
	[InlineData(false, 7, 6, 42, 0)]
	[InlineData(false, int.MaxValue, 2, -2, 1)]
	[InlineData(false, int.MinValue, -1, int.MinValue, 1)]
	[InlineData(true, 7L, 6L, 42L, 0L)]
	[InlineData(true, long.MaxValue, 2L, -2L, 1L)]
	[InlineData(true, long.MinValue, -1L, long.MinValue, 1L)]
	public void SignedOverflowFoldingMatchesProduct(bool wide, long left, long right, long product, long overflow)
	{
		var context = Create(wide, wide ? IR.MulOverflowOut64 : IR.MulOverflowOut32, (ulong)left, (ulong)right);
		BaseTransform folding = wide ? MulOverflowOut64.Instance : MulOverflowOut32.Instance;
		var flag = context.Result2;
		Assert.True(folding.Match(context, null));
		folding.Transform(context, null);
		AssertFlag(context, flag, wide, (ulong)product, (ulong)overflow);
	}

	private static Context Create(bool wide, BaseInstruction instruction, ulong left, ulong right)
	{
		var registers = new VirtualRegisters(!wide);
		var result = wide ? registers.Allocate64() : registers.Allocate32();
		var flag = registers.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction2(instruction, result, flag,
			wide ? Operand.CreateConstant64(left) : Operand.CreateConstant32((uint)left),
			wide ? Operand.CreateConstant64(right) : Operand.CreateConstant32((uint)right));
		return context;
	}

	private static void AssertFlag(Context context, Operand flagOperand, bool wide, ulong product, ulong flag)
	{
		var productNode = context.Node.Previous;
		var flagNode = context.Node;
		Assert.Equal(wide ? IR.Move64 : IR.Move32, productNode.Instruction);
		Assert.Equal(wide ? IR.Move64 : IR.Move32, flagNode.Instruction);
		Assert.Equal(wide ? product : (uint)product, wide ? productNode.Operand1.ConstantUnsigned64 : productNode.Operand1.ConstantUnsigned32);
		Assert.Equal(wide ? flag : (uint)flag, wide ? flagNode.Operand1.ConstantUnsigned64 : flagNode.Operand1.ConstantUnsigned32);
		Assert.Same(flagOperand, flagNode.Result);
	}
}
