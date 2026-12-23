// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.x86.Transforms.Optimizations.Auto.Specific;
using Mosa.Compiler.x86.Transforms.Optimizations.Manual.Rewrite;
using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Compiler.x86.xUnit;

public class BmiOptimizationTests
{
	private static Transform NewTransform(VirtualRegisters registers)
	{
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.Window)).SetValue(transform, 20);
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		return transform;
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AndNotHandlesBothOrdersAndRequiresDeadFlags(bool reverse)
	{
		var registers = new VirtualRegisters(true);
		var a = registers.Allocate32();
		var b = registers.Allocate32();
		var inverted = registers.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(X86.Not32, inverted, a);
		context.AppendInstruction(X86.And32, registers.Allocate32(), reverse ? b : inverted, reverse ? inverted : b);
		var and = new Context(context.Node);
		context.AppendInstruction(X86.Ret);
		var rule = reverse ? (BaseTransform)And32Not32ToAndN32_v1.Instance : And32Not32ToAndN32.Instance;
		var transform = NewTransform(registers);
		Assert.True(rule.Match(and, transform));
		rule.Transform(and, transform);
		Assert.Same(X86.AndN32, and.Instruction);
		Assert.Same(a, and.Operand1);
		Assert.Same(b, and.Operand2);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void IsolateLowestBitHandlesBothOrders(bool reverse)
	{
		var registers = new VirtualRegisters(true);
		var value = registers.Allocate32();
		var negated = registers.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(X86.Neg32, negated, value);
		context.AppendInstruction(X86.And32, registers.Allocate32(), reverse ? negated : value, reverse ? value : negated);
		var and = new Context(context.Node);
		context.AppendInstruction(X86.Ret);
		var rule = reverse ? (BaseTransform)And32Neg32ToBlsi32_v1.Instance : And32Neg32ToBlsi32.Instance;
		var transform = NewTransform(registers);
		Assert.True(rule.Match(and, transform));
		rule.Transform(and, transform);
		Assert.Same(X86.Blsi32, and.Instruction);
		Assert.Same(value, and.Operand1);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ResetLowestBitHandlesSubtractionAndRequiresDeadFlags(bool reverse)
	{
		var registers = new VirtualRegisters(true);
		var value = registers.Allocate32();
		var decremented = registers.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(X86.Sub32, decremented, value, Operand.Constant32_1);
		context.AppendInstruction(X86.And32, registers.Allocate32(), reverse ? decremented : value, reverse ? value : decremented);
		var and = new Context(context.Node);
		context.AppendInstruction(X86.Setcc, ConditionCode.Equal, registers.Allocate32());
		context.AppendInstruction(X86.Ret);
		var rule = reverse ? (BaseTransform)And32Sub32ToBlsr32_v1.Instance : And32Sub32ToBlsr32.Instance;
		var transform = NewTransform(registers);
		Assert.False(rule.Match(and, transform));
		and.Node.Next.Empty();
		Assert.True(rule.Match(and, transform));
		rule.Transform(and, transform);
		Assert.Same(X86.Blsr32, and.Instruction);
		Assert.Same(value, and.Operand1);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void VariableShiftsRequireDeadFlagsAndRegisterCounts(int kind)
	{
		var registers = new VirtualRegisters(true);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var original = new[] { X86.Shl32, X86.Shr32, X86.Sar32 }[kind];
		var replacement = new[] { X86.Shlx32, X86.Shrx32, X86.Sarx32 }[kind];
		var rule = new BaseTransform[] { Shl32ToShlx32.Instance, Shr32ToShrx32.Instance, Sar32ToSarx32.Instance }[kind];
		context.SetInstruction(original, registers.Allocate32(), registers.Allocate32(), registers.Allocate32());
		var shift = new Context(context.Node);
		context.AppendInstruction(X86.Setcc, ConditionCode.Equal, registers.Allocate32());
		context.AppendInstruction(X86.Ret);
		var transform = NewTransform(registers);
		Assert.False(rule.Match(shift, transform));
		shift.Node.Next.Empty();
		Assert.True(rule.Match(shift, transform));
		rule.Transform(shift, transform);
		Assert.Same(replacement, shift.Instruction);
	}

	[Theory]
	[InlineData(0, false, false)]
	[InlineData(0, true, false)]
	[InlineData(1, false, false)]
	[InlineData(1, true, false)]
	[InlineData(2, false, false)]
	[InlineData(2, true, false)]
	[InlineData(0, false, true)]
	[InlineData(0, true, true)]
	[InlineData(1, false, true)]
	[InlineData(1, true, true)]
	[InlineData(2, false, true)]
	[InlineData(2, true, true)]
	public void IrShiftUsesBmiOnlyForVariableCount(int kind, bool constant, bool legacy)
	{
		var registers = new VirtualRegisters(true);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var ir = new[] { IR.ShiftLeft32, IR.ShiftRight32, IR.ArithShiftRight32 }[kind];
		var normal = new[] { X86.Shl32, X86.Shr32, X86.Sar32 }[kind];
		var bmi = new[] { X86.Shlx32, X86.Shrx32, X86.Sarx32 }[kind];
		var rule = new BaseTransform[] { Transforms.BaseIR.ShiftLeft32.Instance, Transforms.BaseIR.ShiftRight32.Instance, Transforms.BaseIR.ArithShiftRight32.Instance }[kind];
		var compiler = (Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Framework.Compiler));
		var settings = new MosaSettings { X86LegacySupport = legacy };
		typeof(Framework.Compiler).GetField("<MosaSettings>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(compiler, settings);
		var transform = NewTransform(registers);
		typeof(Transform).GetProperty(nameof(Transform.Compiler)).SetValue(transform, compiler);
		context.SetInstruction(ir, registers.Allocate32(), registers.Allocate32(), constant ? Operand.Constant32_1 : registers.Allocate32());
		rule.Transform(context, transform);
		Assert.Same(constant || legacy ? normal : bmi, context.Instruction);
	}

	[Fact]
	public void BitExtractMasksVariableCountAndDoesNotClobberLiveFlags()
	{
		var registers = new VirtualRegisters(true);
		var count = registers.Allocate32();
		var value = registers.Allocate32();
		var shifted = registers.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(X86.Shrx32, shifted, value, count);
		context.AppendInstruction(X86.And32, registers.Allocate32(), shifted, Operand.CreateConstant32(255));
		var and = new Context(context.Node);
		context.AppendInstruction(X86.Setcc, ConditionCode.Equal, registers.Allocate32());
		context.AppendInstruction(X86.Ret);
		var transform = NewTransform(registers);
		var rule = And32Shr32ToBextr32.Instance;
		Assert.False(rule.Match(and, transform));
		and.Node.Next.Empty();
		Assert.True(rule.Match(and, transform));
		rule.Transform(and, transform);
		Assert.Same(X86.Bextr32, and.Instruction);
		var or = and.Operand2.Definitions[0];
		Assert.Same(X86.Or32, or.Instruction);
		Assert.Equal(0x800u, or.Operand2.ConstantUnsigned32);
		var mask = or.Operand1.Definitions[0];
		Assert.Same(X86.And32, mask.Instruction);
		Assert.Same(count, mask.Operand1);
		Assert.Equal(31u, mask.Operand2.ConstantUnsigned32);
	}

	[Theory]
	[InlineData(0xFFu, 37u, 0x805u, true)]
	[InlineData(0xFFFFFFFFu, 32u, 0x2000u, true)]
	[InlineData(0u, 3u, 0u, false)]
	[InlineData(0x55u, 3u, 0u, false)]
	public void BitExtractAcceptsOnlyLowContiguousMasks(uint mask, uint count, uint control, bool match)
	{
		var registers = new VirtualRegisters(true);
		var value = registers.Allocate32();
		var shifted = registers.Allocate32();
		var result = registers.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(X86.Shr32, shifted, value, Operand.CreateConstant32(count));
		context.AppendInstruction(X86.And32, result, shifted, Operand.CreateConstant32(mask));
		var and = new Context(context.Node);
		context.AppendInstruction(X86.Ret);
		var transform = NewTransform(registers);
		var rule = And32Shr32ToBextr32.Instance;
		Assert.Equal(match, rule.Match(and, transform));
		if (!match) return;
		rule.Transform(and, transform);
		Assert.Same(X86.Bextr32, and.Instruction);
		Assert.Same(result, and.Result);
		Assert.Same(value, and.Operand1);
		Assert.Equal(control, and.Operand2.Definitions[0].Operand1.ConstantUnsigned32);
	}
}
