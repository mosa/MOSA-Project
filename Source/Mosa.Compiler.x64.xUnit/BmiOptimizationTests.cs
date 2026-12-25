// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.x64.Transforms.Optimizations.Manual.Rewrite;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class BmiOptimizationTests
{
	[Theory]
	[InlineData(0, false, false)]
	[InlineData(1, false, false)]
	[InlineData(2, false, false)]
	[InlineData(0, true, false)]
	[InlineData(1, true, false)]
	[InlineData(2, true, false)]
	[InlineData(0, false, true)]
	[InlineData(1, false, true)]
	[InlineData(2, false, true)]
	[InlineData(0, true, true)]
	[InlineData(1, true, true)]
	[InlineData(2, true, true)]
	public void IrShiftSelectsInstructionByWidthAndCount(int kind, bool wide, bool constant)
	{
		var registers = new VirtualRegisters(false);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var ir = wide ? new[] { IR.ShiftLeft64, IR.ShiftRight64, IR.ArithShiftRight64 }[kind] : new[] { IR.ShiftLeft32, IR.ShiftRight32, IR.ArithShiftRight32 }[kind];
		var normal = wide ? new[] { X64.Shl64, X64.Shr64, X64.Sar64 }[kind] : new[] { X64.Shl32, X64.Shr32, X64.Sar32 }[kind];
		var bmi = wide ? new[] { X64.Shlx64, X64.Shrx64, X64.Sarx64 }[kind] : new[] { X64.Shlx32, X64.Shrx32, X64.Sarx32 }[kind];
		var rule = wide ? new BaseTransform[] { Transforms.BaseIR.ShiftLeft64.Instance, Transforms.BaseIR.ShiftRight64.Instance, Transforms.BaseIR.ArithShiftRight64.Instance }[kind] : new BaseTransform[] { Transforms.BaseIR.ShiftLeft32.Instance, Transforms.BaseIR.ShiftRight32.Instance, Transforms.BaseIR.ArithShiftRight32.Instance }[kind];
		foreach (var generation in new[] { "Base", "SandyBridge", "Modern" })
		{
			var compiler = (Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Framework.Compiler));
			var settings = new Mosa.Utility.Configuration.MosaSettings { CpuGeneration = generation };
			var features = new Architecture().GetTargetCpuFeatures(settings);
			typeof(Framework.Compiler).GetField("<CpuFeatures>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(compiler, features);
			var transform = new Transform();
			typeof(Transform).GetProperty(nameof(Transform.Compiler)).SetValue(transform, compiler);
			context.SetInstruction(ir, wide ? registers.Allocate64() : registers.Allocate32(), wide ? registers.Allocate64() : registers.Allocate32(), constant ? Operand.Constant32_1 : registers.Allocate32());

			rule.Transform(context, transform);

			Assert.Same(constant || !CpuFeatures.Contains(features, CpuFeature.Bmi2) ? normal : bmi, context.Instruction);
		}
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void BitExtractBuildsControlForBothWidths(bool wide, bool constant)
	{
		var registers = new VirtualRegisters(false);
		var value = wide ? registers.Allocate64() : registers.Allocate32();
		var shifted = wide ? registers.Allocate64() : registers.Allocate32();
		var count = constant ? Operand.CreateConstant32(69) : registers.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(wide ? X64.Shrx64 : X64.Shrx32, shifted, value, count);
		context.AppendInstruction(wide ? X64.And64 : X64.And32, wide ? registers.Allocate64() : registers.Allocate32(), shifted, wide ? Operand.CreateConstant64(255) : Operand.CreateConstant32(255));
		var and = new Context(context.Node);
		context.AppendInstruction(X64.Ret);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.Window)).SetValue(transform, 20);
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		BaseTransform rule = wide ? And64Shr64ToBextr64.Instance : And32Shr32ToBextr32.Instance;

		Assert.True(rule.Match(and, transform));
		rule.Transform(and, transform);
		Assert.Same(wide ? X64.Bextr64 : X64.Bextr32, and.Instruction);
		Assert.Same(value, and.Operand1);
		var control = and.Operand2.Definitions[0];
		if (constant)
		{
			Assert.Same(X64.Mov32, control.Instruction);
			Assert.Equal(0x805u, control.Operand1.ConstantUnsigned32);
		}
		else
		{
			Assert.Same(X64.Or32, control.Instruction);
			Assert.Equal(0x800u, control.Operand2.ConstantUnsigned32);
			var start = control.Operand1.Definitions[0];
			Assert.Same(X64.And32, start.Instruction);
			Assert.Same(count, start.Operand1);
			Assert.Equal(wide ? 63u : 31u, start.Operand2.ConstantUnsigned32);
		}
	}

	[Theory]
	[InlineData(0xFFul, 69u, 0x805u, true)]
	[InlineData(ulong.MaxValue, 64u, 0x4000u, true)]
	[InlineData(0ul, 3u, 0u, false)]
	[InlineData(0x55ul, 3u, 0u, false)]
	public void BitExtract64UsesMaskedShiftCountAndLowContiguousMask(ulong mask, uint count, uint control, bool match)
	{
		var registers = new VirtualRegisters(false);
		var value = registers.Allocate64();
		var shifted = registers.Allocate64();
		var result = registers.Allocate64();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(X64.Shr64, shifted, value, Operand.CreateConstant32(count));
		context.AppendInstruction(X64.And64, result, Operand.CreateConstant64(mask), shifted);
		var and = new Context(context.Node);
		context.AppendInstruction(X64.Ret);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.Window)).SetValue(transform, 20);
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		var rule = And64Shr64ToBextr64.Instance;

		Assert.Equal(match, rule.Match(and, transform));
		if (!match) return;
		rule.Transform(and, transform);
		Assert.Same(X64.Bextr64, and.Instruction);
		Assert.Same(result, and.Result);
		Assert.Same(value, and.Operand1);
		Assert.Equal(control, and.Operand2.Definitions[0].Operand1.ConstantUnsigned32);
	}
}
