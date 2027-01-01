// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Transforms.Optimizations.Auto.ConstantFolding;
using Mosa.Compiler.Framework.Transforms.Optimizations.Auto.Rewrite;
using Mosa.Compiler.Framework.Transforms.Optimizations.Auto.Simplification;
using Mosa.Compiler.Framework.Transforms.Optimizations.Auto.StrengthReduction;
using Xunit;
using X86 = Mosa.Compiler.x86.X86;
using X64 = Mosa.Compiler.x64.X64;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class GeneratedOptimizationRuleTests
{
	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void BitwiseByNegativeOneRulesMatchAndRewrite(bool wide, bool swapped)
	{
		BaseInstruction[] originals = wide ? [IR.Or64, IR.And64, IR.Xor64] : [IR.Or32, IR.And32, IR.Xor32];
		BaseInstruction[] replacements = wide ? [IR.Move64, IR.Move64, IR.Not64] : [IR.Move32, IR.Move32, IR.Not32];
		BaseTransform[] rules = (wide, swapped) switch
		{
			(false, false) => [Or32ByNegative1.Instance, And32ByNegative1.Instance, Xor32ByNegative1.Instance],
			(false, true) => [Or32ByNegative1_v1.Instance, And32ByNegative1_v1.Instance, Xor32ByNegative1_v1.Instance],
			(true, false) => [Or64ByNegative1.Instance, And64ByNegative1.Instance, Xor64ByNegative1.Instance],
			_ => [Or64ByNegative1_v1.Instance, And64ByNegative1_v1.Instance, Xor64ByNegative1_v1.Instance],
		};

		for (var index = 0; index < rules.Length; index++)
		{
			var registers = new VirtualRegisters(!wide);
			var result = wide ? registers.Allocate64() : registers.Allocate32();
			var value = wide ? registers.Allocate64() : registers.Allocate32();
			var allOnes = wide ? Operand.CreateConstant64(ulong.MaxValue) : Operand.CreateConstant32(uint.MaxValue);
			var zero = wide ? Operand.Constant64_0 : Operand.Constant32_0;
			var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
			context.SetInstruction(originals[index], result, swapped ? allOnes : value, swapped ? value : allOnes);
			var rule = rules[index];

			Assert.Equal(80, rule.Priority);
			Assert.Contains(rule, Mosa.Compiler.Framework.Transforms.Optimizations.Auto.AutoTransforms.List);
			Assert.True(rule.Match(context, null));
			if (swapped)
				context.Operand1 = zero;
			else
				context.Operand2 = zero;

			Assert.False(rule.Match(context, null));
			if (swapped)
				context.Operand1 = allOnes;
			else
				context.Operand2 = allOnes;

			rule.Transform(context, null);
			Assert.Same(replacements[index], context.Instruction);
			Assert.Same(result, context.Result);
			if (index == 0)
				Assert.Equal(wide ? ulong.MaxValue : uint.MaxValue, context.Operand1.ConstantUnsigned64);
			else
				Assert.Same(value, context.Operand1);
		}
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ManagedPointerAddressFoldRequiresZeroOffsetAndParameter(bool is32Bit)
	{
		var registers = new VirtualRegisters(is32Bit);
		var parameters = new Parameters(is32Bit);
		var parameter = parameters.Allocate(PrimitiveType.ManagedPointer, ElementType.ManagedPointer, "value", 8, is32Bit ? 4u : 8u);
		var address = registers.AllocateManagedPointer();
		var result = registers.AllocateManagedPointer();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(IR.AddressOf, address, parameter);
		context.AppendInstruction(IR.LoadManagedPointer, result, address, Operand.Constant32_1);
		var rule = LoadManagedPointerAddressFold.Instance;

		Assert.Same(IR.LoadManagedPointer, rule.Instruction);
		Assert.Contains(rule, Mosa.Compiler.Framework.Transforms.Optimizations.Auto.AutoTransforms.List);
		Assert.False(rule.Match(context, null));
		context.Operand2 = Operand.Constant32_0;
		address.Definitions[0].Operand1 = registers.AllocateManagedPointer();
		Assert.False(rule.Match(context, null));
		address.Definitions[0].Operand1 = parameters.Allocate(PrimitiveType.R4, ElementType.R4, "floatValue", 16, 4);
		Assert.False(rule.Match(context, null));
		address.Definitions[0].Operand1 = parameter;
		Assert.True(rule.Match(context, null));
		rule.Transform(context, null);
		Assert.Same(IR.LoadParamManagedPointer, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(parameter, context.Operand1);
		Assert.Equal(1, context.OperandCount);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void IfThenElseCompareZeroCoversBothOperandOrders(bool wide)
	{
		BaseTransform[] rules = wide
			? [IfThenElse64Compare64v1.Instance, IfThenElse64Compare64v2.Instance, IfThenElse64Compare64v3.Instance, IfThenElse64Compare64v4.Instance]
			: [IfThenElse32Compare32v1.Instance, IfThenElse32Compare32v2.Instance, IfThenElse32Compare32v3.Instance, IfThenElse32Compare32v4.Instance];

		for (var index = 0; index < rules.Length; index++)
		{
			var registers = new VirtualRegisters(!wide);
			var value = wide ? registers.Allocate64() : registers.Allocate32();
			var condition = wide ? registers.Allocate64() : registers.Allocate32();
			var result = wide ? registers.Allocate64() : registers.Allocate32();
			var first = wide ? registers.Allocate64() : registers.Allocate32();
			var second = wide ? registers.Allocate64() : registers.Allocate32();
			var zero = wide ? Operand.Constant64_0 : Operand.Constant32_0;
			var zeroFirst = index == 1 || index == 2;
			var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
			context.SetInstruction(wide ? IR.Compare64x64 : IR.Compare32x32, index < 2 ? ConditionCode.Equal : ConditionCode.NotEqual, condition, zeroFirst ? zero : value, zeroFirst ? value : zero);
			context.AppendInstruction(wide ? IR.IfThenElse64 : IR.IfThenElse32, result, condition, first, second);

			for (var candidate = 0; candidate < rules.Length; candidate++)
				Assert.Equal(candidate == index, rules[candidate].Match(context, null));

			rules[index].Transform(context, null);
			Assert.Same(value, context.Operand1);
			Assert.Same(index < 2 ? second : first, context.Operand2);
			Assert.Same(index < 2 ? first : second, context.Operand3);
			Assert.Same(result, context.Result);
		}
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void SubtractFromZeroIsRegisteredAsSimplification(int platform)
	{
		var wide = platform == 2;
		var registers = new VirtualRegisters(!wide);
		var value = wide ? registers.Allocate64() : registers.Allocate32();
		var result = wide ? registers.Allocate64() : registers.Allocate32();
		var zero = wide ? Operand.Constant64_0 : Operand.Constant32_0;
		var subtract = platform == 0 ? X86.Sub32 : wide ? X64.Sub64 : X64.Sub32;
		var negate = platform == 0 ? X86.Neg32 : wide ? X64.Neg64 : X64.Neg32;
		BaseTransform rule = platform == 0 ? Mosa.Compiler.x86.Transforms.Optimizations.Auto.Simplification.Sub32FromZero.Instance
			: wide ? Mosa.Compiler.x64.Transforms.Optimizations.Auto.Simplification.Sub64FromZero.Instance
			: Mosa.Compiler.x64.Transforms.Optimizations.Auto.Simplification.Sub32FromZero.Instance;
		var rules = platform == 0 ? Mosa.Compiler.x86.Transforms.Optimizations.Auto.AutoTransforms.List : Mosa.Compiler.x64.Transforms.Optimizations.Auto.AutoTransforms.List;
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(subtract, result, zero, value);

		Assert.Contains(rule, rules);
		Assert.True(rule.Match(context, null));
		rule.Transform(context, null);
		Assert.Same(negate, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(value, context.Operand1);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void UnusedArithmeticSecondResultIsRemoved(bool wide, bool used)
	{
		BaseInstruction[] originals = wide
			? [IR.AddCarryOut64, IR.AddOverflowOut64, IR.SubCarryOut64, IR.SubOverflowOut64, IR.MulCarryOut64, IR.MulOverflowOut64]
			: [IR.AddCarryOut32, IR.AddOverflowOut32, IR.SubCarryOut32, IR.SubOverflowOut32, IR.MulCarryOut32, IR.MulOverflowOut32];
		BaseInstruction[] replacements = wide
			? [IR.Add64, IR.Add64, IR.Sub64, IR.Sub64, IR.MulSigned64, IR.MulSigned64]
			: [IR.Add32, IR.Add32, IR.Sub32, IR.Sub32, IR.MulSigned32, IR.MulSigned32];
		BaseTransform[] rules = wide
			? [AddCarryOut64CarryNotUsed.Instance, AddOverflowOut64OverflowNotUsed.Instance, SubCarryOut64CarryNotUsed.Instance, SubOverflowOut64CarryNotUsed.Instance, MulCarryOut64CarryNotUsed.Instance, MulOverflowOut64CarryNotUsed.Instance]
			: [AddCarryOut32CarryNotUsed.Instance, AddOverflowOut32OverflowNotUsed.Instance, SubCarryOut32CarryNotUsed.Instance, SubOverflowOut32CarryNotUsed.Instance, MulCarryOut32CarryNotUsed.Instance, MulOverflowOut32CarryNotUsed.Instance];

		for (var index = 0; index < rules.Length; index++)
		{
			var registers = new VirtualRegisters(!wide);
			var result = wide ? registers.Allocate64() : registers.Allocate32();
			var flag = registers.Allocate32();
			var left = wide ? registers.Allocate64() : registers.Allocate32();
			var right = wide ? registers.Allocate64() : registers.Allocate32();
			var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
			context.SetInstruction2(originals[index], result, flag, left, right);

			if (used)
				new Context(context.Node).AppendInstruction(IR.Move32, registers.Allocate32(), flag);

			Assert.Contains(context.Node, flag.Definitions);
			Assert.Equal(!used, rules[index].Match(context, null));
			if (used)
				continue;

			rules[index].Transform(context, null);
			Assert.Same(replacements[index], context.Instruction);
			Assert.Same(result, context.Result);
			Assert.Same(left, context.Operand1);
			Assert.Same(right, context.Operand2);
			Assert.Equal(1, context.ResultCount);
			Assert.Null(context.Result2);
			Assert.Empty(flag.Definitions);
			Assert.Contains(context.Node, result.Definitions);
		}
	}

	[Theory]
	[InlineData(0, false)]
	[InlineData(0, true)]
	[InlineData(1, false)]
	[InlineData(1, true)]
	[InlineData(2, false)]
	[InlineData(2, true)]
	public void LeaRewriteRemovesOnlyAnUnusedSecondResult(int platform, bool used)
	{
		var wide = platform == 2;
		var registers = new VirtualRegisters(!wide);
		var result = wide ? registers.Allocate64() : registers.Allocate32();
		var high = wide ? registers.Allocate64() : registers.Allocate32();
		var value = wide ? registers.Allocate64() : registers.Allocate32();
		var multiplier = wide ? Operand.CreateConstant64(3) : Operand.CreateConstant32(3);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var multiply = platform == 0 ? X86.Mul32 : wide ? X64.Mul64 : X64.Mul32;
		var lea = platform == 0 ? X86.Lea32 : wide ? X64.Lea64 : X64.Lea32;
		BaseTransform rule = platform == 0 ? Mosa.Compiler.x86.Transforms.Optimizations.Auto.Lea.Mul32ToLea32By3Or5Or9.Instance
			: wide ? Mosa.Compiler.x64.Transforms.Optimizations.Auto.Lea.Mul64ToLea64By3Or5Or9.Instance
			: Mosa.Compiler.x64.Transforms.Optimizations.Auto.Lea.Mul32ToLea32By3Or5Or9.Instance;
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.Window)).SetValue(transform, 4);
		context.SetInstruction2(multiply, result, high, value, multiplier);
		var after = new Context(context.Node);

		if (used)
			after.AppendInstruction(wide ? IR.Move64 : IR.Move32, wide ? registers.Allocate64() : registers.Allocate32(), high);

		after.AppendInstruction(IR.Epilogue);
		Assert.Equal(!used, rule.Match(context, transform));
		if (used)
			return;

		rule.Transform(context, transform);
		Assert.Same(lea, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(value, context.Operand1);
		Assert.Same(value, context.Operand2);
		Assert.Equal(2ul, context.Operand3.ConstantUnsigned64);
		Assert.Equal(0ul, context.Operand4.ConstantUnsigned64);
		Assert.Equal(1, context.ResultCount);
		Assert.Null(context.Result2);
		Assert.Empty(high.Definitions);
		Assert.Contains(context.Node, result.Definitions);
	}
}
