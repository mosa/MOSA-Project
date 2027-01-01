// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Transforms.Optimizations.Auto.ConstantFolding;
using Mosa.Compiler.Framework.Transforms.Optimizations.Manual.ConstantFolding;
using Xunit;
using AutoAddCarryIn32 = Mosa.Compiler.Framework.Transforms.Optimizations.Auto.ConstantFolding.AddCarryIn32;
using AutoAddCarryIn64 = Mosa.Compiler.Framework.Transforms.Optimizations.Auto.ConstantFolding.AddCarryIn64;
using AutoSubCarryIn32 = Mosa.Compiler.Framework.Transforms.Optimizations.Auto.ConstantFolding.SubCarryIn32;
using AutoSubCarryIn64 = Mosa.Compiler.Framework.Transforms.Optimizations.Auto.ConstantFolding.SubCarryIn64;
using ManualCompare64x32 = Mosa.Compiler.Framework.Transforms.Optimizations.Manual.ConstantFolding.Compare64x32;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class CarryAndCompareFoldingTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void CarryInConstantFoldingUsesRawThirdOperand(bool wide)
	{
		var registers = new VirtualRegisters(!wide);
		var result = wide ? registers.Allocate64() : registers.Allocate32();
		var add = CreateContext(wide ? IR.AddCarryIn64 : IR.AddCarryIn32, result,
			Constant(wide, 100), Constant(wide, 30), Constant(wide, 5));
		var subtract = CreateContext(wide ? IR.SubCarryIn64 : IR.SubCarryIn32, result,
			Constant(wide, 100), Constant(wide, 30), Constant(wide, 5));
		BaseTransform addFolding = wide ? AutoAddCarryIn64.Instance : AutoAddCarryIn32.Instance;
		BaseTransform subtractFolding = wide ? AutoSubCarryIn64.Instance : AutoSubCarryIn32.Instance;

		Assert.True(addFolding.Match(add, null));
		addFolding.Transform(add, null);
		Assert.True(subtractFolding.Match(subtract, null));
		subtractFolding.Transform(subtract, null);

		Assert.Equal(wide ? IR.Move64 : IR.Move32, add.Instruction);
		Assert.Equal(135ul, add.Result.IsInt64 ? add.Operand1.ConstantUnsigned64 : add.Operand1.ConstantUnsigned32);
		Assert.Equal(wide ? IR.Move64 : IR.Move32, subtract.Instruction);
		Assert.Equal(65ul, subtract.Result.IsInt64 ? subtract.Operand1.ConstantUnsigned64 : subtract.Operand1.ConstantUnsigned32);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void SubCarryInOutsideFoldsPreserveEveryOperand(bool wide)
	{
		var registers = new VirtualRegisters(!wide);
		var result = wide ? registers.Allocate64() : registers.Allocate32();
		var value = wide ? registers.Allocate64() : registers.Allocate32();
		var ir = wide ? IR.SubCarryIn64 : IR.SubCarryIn32;
		var expected = wide ? IR.Sub64 : IR.Sub32;
		var outside1 = CreateContext(ir, result, Constant(wide, 100), value, Constant(wide, 5));
		var outside2 = CreateContext(ir, result, value, Constant(wide, 30), Constant(wide, 5));
		BaseTransform first = wide ? SubCarryIn64Outside1.Instance : SubCarryIn32Outside1.Instance;
		BaseTransform second = wide ? SubCarryIn64Outside2.Instance : SubCarryIn32Outside2.Instance;

		Assert.True(first.Match(outside1, null));
		first.Transform(outside1, null);
		Assert.True(second.Match(outside2, null));
		second.Transform(outside2, null);

		Assert.Same(expected, outside1.Instruction);
		Assert.Equal(95ul, outside1.Operand1.ConstantUnsigned64);
		Assert.Same(value, outside1.Operand2);
		Assert.Equal(2, outside1.OperandCount);
		Assert.Same(expected, outside2.Instruction);
		Assert.Same(value, outside2.Operand1);
		Assert.Equal(35ul, outside2.Operand2.ConstantUnsigned64);
	}

	[Fact]
	public void Compare64x32ConstantFoldingDoesNotTruncateInputs()
	{
		var registers = new VirtualRegisters(false);
		var result = registers.Allocate32();
		var context = CreateContext(IR.Compare64x32, result, Operand.CreateConstant64(0x100000000), Operand.Constant64_0);
		context.ConditionCode = ConditionCode.NotEqual;

		Assert.True(ManualCompare64x32.Instance.Match(context, null));
		ManualCompare64x32.Instance.Transform(context, null);

		Assert.Same(IR.Move32, context.Instruction);
		Assert.Equal(1u, context.Operand1.ConstantUnsigned32);
	}

	private static Operand Constant(bool wide, ulong value)
		=> wide ? Operand.CreateConstant64(value) : Operand.CreateConstant32((uint)value);

	private static Context CreateContext(BaseInstruction instruction, Operand result, params Operand[] operands)
	{
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		switch (operands.Length)
		{
			case 2:
				context.SetInstruction(instruction, result, operands[0], operands[1]);
				break;
			case 3:
				context.SetInstruction(instruction, result, operands[0], operands[1], operands[2]);
				break;
			default:
				throw new ArgumentOutOfRangeException(nameof(operands));
		}
		return context;
	}
}
