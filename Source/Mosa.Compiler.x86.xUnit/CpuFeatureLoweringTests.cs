// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.x86.Stages;
using Mosa.Compiler.x86.Transforms.Optimizations.Auto.Specific;
using Mosa.Compiler.x86.Transforms.Optimizations.Manual.Rewrite;
using Xunit;

namespace Mosa.Compiler.x86.xUnit;

public class CpuFeatureLoweringTests
{
	private static Transform CreateTransform(VirtualRegisters registers, CpuFeature features)
	{
		var compiler = (Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Framework.Compiler));
		typeof(Framework.Compiler).GetField("<CpuFeatures>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(compiler, features);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.Compiler)).SetValue(transform, compiler);
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		typeof(Transform).GetProperty(nameof(Transform.Window)).SetValue(transform, 20);
		return transform;
	}

	[Theory]
	[InlineData("Popcnt32", CpuFeature.Popcnt)]
	[InlineData("Lzcnt32", CpuFeature.Bmi1)]
	[InlineData("Tzcnt32", CpuFeature.Bmi1)]
	public void BitCountIntrinsicsHaveCorrectSoftwareFallback(string name, CpuFeature feature)
	{
		var registers = new VirtualRegisters(true);
		var input = registers.Allocate32();
		var result = registers.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(IR.Move32, result, input);
		var first = context.Node;
		var handler = typeof(X86).Assembly.GetType("Mosa.Compiler.x86.Intrinsic.IntrinsicMethods").GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
		handler.Invoke(null, [context, CreateTransform(registers, CpuFeature.None)]);
		var last = context.Node;
		var random = new Random(1234);
		var values = new List<uint> { 0, 1, 2, 0x80000000, uint.MaxValue, 0x55555555, 0xAAAAAAAA };
		for (var i = 0; i < 256; i++)
			values.Add((uint)random.NextInt64(0, 1L << 32));

		foreach (var value in values)
		{
			var registersState = new Dictionary<Operand, uint> { [input] = value };
			for (var node = first; ; node = node.Next)
			{
				uint Read(Operand operand) => operand.IsResolvedConstant ? operand.ConstantUnsigned32 : registersState[operand];
				var a = Read(node.Operand1);
				var b = node.OperandCount > 1 ? Read(node.Operand2) : 0;
				uint actual;
				if (node.Instruction == X86.Mov32) actual = a;
				else if (node.Instruction == X86.Not32) actual = ~a;
				else if (node.Instruction == X86.Shr32) actual = a >> (int)b;
				else if (node.Instruction == X86.Or32) actual = a | b;
				else if (node.Instruction == X86.And32) actual = a & b;
				else if (node.Instruction == X86.Sub32) actual = unchecked(a - b);
				else if (node.Instruction == X86.Add32) actual = unchecked(a + b);
				else throw new InvalidOperationException(node.Instruction.ToString());
				registersState[node.Result] = actual;
				if (node == last) break;
			}

			var expected = name switch
			{
				"Popcnt32" => BitOperations.PopCount(value),
				"Lzcnt32" => BitOperations.LeadingZeroCount(value),
				_ => BitOperations.TrailingZeroCount(value)
			};
			Assert.Equal((uint)expected, registersState[result]);
		}

		context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(IR.Move32, result, input);
		handler.Invoke(null, [context, CreateTransform(registers, feature)]);
		Assert.Same(name switch { "Popcnt32" => X86.Popcnt32, "Lzcnt32" => X86.Lzcnt32, _ => X86.Tzcnt32 }, context.Instruction);
	}

	[Theory]
	[InlineData("Shlx32", false)]
	[InlineData("Shlx32", true)]
	[InlineData("Shrx32", false)]
	[InlineData("Shrx32", true)]
	[InlineData("Sarx32", false)]
	[InlineData("Sarx32", true)]
	public void VariableShiftIntrinsicsUseRequiredFeature(string name, bool enabled)
	{
		var registers = new VirtualRegisters(true);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var result = registers.Allocate32();
		var value = registers.Allocate32();
		var count = registers.Allocate32();
		context.SetInstruction(IR.ShiftLeft32, result, value, count);
		var handler = typeof(X86).Assembly.GetType("Mosa.Compiler.x86.Intrinsic.IntrinsicMethods").GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
		handler.Invoke(null, [context, CreateTransform(registers, enabled ? CpuFeature.Bmi2 : CpuFeature.None)]);
		var expected = name switch
		{
			"Shlx32" => enabled ? X86.Shlx32 : X86.Shl32,
			"Shrx32" => enabled ? X86.Shrx32 : X86.Shr32,
			_ => enabled ? X86.Sarx32 : X86.Sar32
		};
		Assert.Same(expected, context.Instruction);
		Assert.Same(result, context.Result);
		Assert.Same(value, context.Operand1);
		Assert.Same(count, context.Operand2);
	}

	[Fact]
	public void GeneratedTransformsRetainIdentityAndRequireTheirFeatures()
	{
		_ = new OptimizationStage();
		BaseTransform[] bmi2 = [Shl32ToShlx32.Instance, Shr32ToShrx32.Instance, Sar32ToSarx32.Instance];
		BaseTransform[] bmi1 = [And32Add32ToBlsr32.Instance, And32Add32ToBlsr32_v1.Instance,
			And32Add32ToBlsr32_v2.Instance, And32Add32ToBlsr32_v3.Instance,
			And32Neg32ToBlsi32.Instance, And32Neg32ToBlsi32_v1.Instance,
			And32Sub32ToBlsr32.Instance, And32Sub32ToBlsr32_v1.Instance,
			And32Not32ToAndN32.Instance, And32Not32ToAndN32_v1.Instance,
			And32Shr32ToBextr32.Instance];
		Assert.All(bmi2, rule => Assert.Equal(CpuFeature.Bmi2, rule.EffectiveRequiredFeatures));
		Assert.All(bmi1, rule => Assert.Equal(CpuFeature.Bmi1, rule.EffectiveRequiredFeatures));

		var registers = new VirtualRegisters(true);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(X86.Shl32, registers.Allocate32(), registers.Allocate32(), registers.Allocate32());
		var shift = new Context(context.Node);
		context.AppendInstruction(X86.Ret);
		context = shift;
		Assert.False(CreateTransform(registers, CpuFeature.None).ApplyTransform(context, Shl32ToShlx32.Instance));
		Assert.Same(X86.Shl32, context.Instruction);
		Assert.True(CreateTransform(registers, CpuFeature.Bmi2).ApplyTransform(context, Shl32ToShlx32.Instance));
		Assert.Same(X86.Shlx32, context.Instruction);
	}
}
