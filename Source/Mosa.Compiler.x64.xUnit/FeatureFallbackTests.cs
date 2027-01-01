// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class FeatureFallbackTests
{
	private static (Node Start, Operand Input, Operand Result) Lower(string name, bool wide, bool floating, CpuFeature features)
	{
		var registers = new VirtualRegisters(false);
		var input = floating ? (wide ? registers.AllocateR8() : registers.AllocateR4()) : (wide ? registers.Allocate64() : registers.Allocate32());
		var result = floating ? (wide ? registers.AllocateR8() : registers.AllocateR4()) : (wide ? registers.Allocate64() : registers.Allocate32());
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(wide ? IR.Move64 : IR.Move32, result, input);
		var start = context.Node;
		var compiler = (Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Framework.Compiler));
		typeof(Framework.Compiler).GetField("<CpuFeatures>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(compiler, features);
		var transform = new Transform { LocalStack = new LocalStack(false) };
		typeof(Transform).GetProperty(nameof(Transform.Compiler)).SetValue(transform, compiler);
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		var handler = typeof(X64).Assembly.GetType("Mosa.Compiler.x64.Intrinsic.IntrinsicMethods").GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
		handler.Invoke(null, [context, transform]);
		return (start, input, result);
	}

	private static ulong Evaluate(Node start, Operand input, Operand result, ulong value, uint mxcsr = 0, Action<ulong> onProbe = null)
	{
		var values = new Dictionary<Operand, ulong> { [input] = value };
		ulong Read(Operand operand) => operand.IsResolvedConstant ? operand.ConstantUnsigned64 : values[operand];

		for (var node = start; !node.IsBlockEndInstruction; node = node.Next)
		{
			var op = node.Instruction;
			if (op == IR.AddressOf)
			{
				values[node.Result] = 1;
				continue;
			}

			if (op.Name == "StoreMxcsr")
				continue;

			if (op.Name == "RoundExceptionProbe")
			{
				onProbe?.Invoke(Read(node.Operand1));
				values[node.Result] = 0;
				continue;
			}

			if (op == IR.Load32)
			{
				values[node.Result] = mxcsr;
				continue;
			}

			var a = Read(node.Operand1);
			var b = node.OperandCount > 1 ? Read(node.Operand2) : 0;
			ulong v;

			if (op == IR.Move32 || op == IR.Move64 || op == IR.ZeroExtend32x64 || op == X64.Movss || op == X64.Movsd || op == X64.Movdi64sd || op == X64.Movdsdi64)
				v = a;
			else if (op == IR.Add32 || op == IR.Add64)
				v = unchecked(a + b);
			else if (op == IR.Sub32 || op == IR.Sub64)
				v = unchecked(a - b);
			else if (op == IR.And32 || op == IR.And64)
				v = a & b;
			else if (op == IR.Or32 || op == IR.Or64)
				v = a | b;
			else if (op == IR.Xor32 || op == IR.Xor64)
				v = a ^ b;
			else if (op == IR.ShiftRight32)
				v = (uint)a >> (int)(b & 31);
			else if (op == IR.ShiftRight64)
				v = a >> (int)(b & 63);
			else if (op == IR.ShiftLeft64)
				v = a << (int)(b & 63);
			else if (op == IR.Compare64x64)
				v = node.ConditionCode switch
				{
					ConditionCode.Equal => a == b ? 1ul : 0ul,
					ConditionCode.NotEqual => a != b ? 1ul : 0ul,
					ConditionCode.UnsignedLess => a < b ? 1ul : 0ul,
					ConditionCode.UnsignedGreaterOrEqual => a >= b ? 1ul : 0ul,
					_ => throw new InvalidOperationException(node.ConditionCode.ToString())
				};
			else
				throw new InvalidOperationException(op.ToString());

			values[node.Result] = node.Result.IsInt32 ? (uint)v : v;
		}

		return values[result];
	}

	[Theory]
	[InlineData("Popcnt", false)]
	[InlineData("Popcnt", true)]
	[InlineData("Lzcnt", false)]
	[InlineData("Lzcnt", true)]
	[InlineData("Tzcnt", false)]
	[InlineData("Tzcnt", true)]
	public void BitCountFallbackMatchesReference(string kind, bool wide)
	{
		var (start, input, result) = Lower(kind + (wide ? "64" : "32"), wide, false, CpuFeature.None);
		var random = new Random(1234);
		var inputs = new List<ulong> { 0, 1, 2, 3, 0x80000000, uint.MaxValue, 0x8000000000000000, ulong.MaxValue };
		for (var i = 0; i < 256; i++)
			inputs.Add((ulong)random.NextInt64());

		foreach (var value in inputs)
		{
			var expected = kind switch
			{
				"Popcnt" => wide ? BitOperations.PopCount(value) : BitOperations.PopCount((uint)value),
				"Lzcnt" => wide ? BitOperations.LeadingZeroCount(value) : BitOperations.LeadingZeroCount((uint)value),
				_ => wide ? BitOperations.TrailingZeroCount(value) : BitOperations.TrailingZeroCount((uint)value)
			};
			Assert.Equal((ulong)expected, Evaluate(start, input, result, value));
		}
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void RoundFallbackMatchesReference(bool wide, bool ceiling)
	{
		var name = (wide ? "Roundsd2" : "Roundss2") + (ceiling ? "Positive" : "Negative");
		var (start, input, result) = Lower(name, wide, true, CpuFeature.None);
		var random = new Random(5678);
		var inputs = new List<ulong> { 0, wide ? 0x8000000000000000ul : 0x80000000ul, 1, wide ? 0x7ff0000000000000ul : 0x7f800000ul, wide ? 0xfff0000000000000ul : 0xff800000ul };
		for (var i = 0; i < 2048; i++)
			inputs.Add(wide ? (ulong)random.NextInt64() ^ ((ulong)random.Next(2) << 63) : (uint)random.NextInt64(0, 1L << 32));

		foreach (var bits in inputs)
		{
			if (wide)
			{
				var value = BitConverter.Int64BitsToDouble((long)bits);
				if (double.IsNaN(value)) continue;
				var expected = ceiling ? Math.Ceiling(value) : Math.Floor(value);
				Assert.Equal((ulong)BitConverter.DoubleToInt64Bits(expected), Evaluate(start, input, result, bits));
			}
			else
			{
				var value = BitConverter.Int32BitsToSingle((int)bits);
				if (float.IsNaN(value)) continue;
				var expected = ceiling ? MathF.Ceiling(value) : MathF.Floor(value);
				Assert.Equal((uint)BitConverter.SingleToInt32Bits(expected), (uint)Evaluate(start, input, result, bits));
			}
		}
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void RoundFallbackHonorsDazForSignedSubnormals(bool wide, bool ceiling)
	{
		var name = (wide ? "Roundsd2" : "Roundss2") + (ceiling ? "Positive" : "Negative");
		var (start, input, result) = Lower(name, wide, true, CpuFeature.None);
		var sign = wide ? 0x8000000000000000ul : 0x80000000ul;
		var one = wide ? 0x3ff0000000000000ul : 0x3f800000ul;
		var largest = wide ? 0xffffffffffffful : 0x7ffffful;

		foreach (var magnitude in new[] { 1ul, largest })
		{
			Assert.Equal(0ul, Evaluate(start, input, result, magnitude, 0x40));
			Assert.Equal(sign, Evaluate(start, input, result, sign | magnitude, 0x40));
			Assert.Equal(ceiling ? one : 0ul, Evaluate(start, input, result, magnitude));
			Assert.Equal(ceiling ? sign : sign | one, Evaluate(start, input, result, sign | magnitude));
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void RoundFallbackSelectsPrecisionAndInvalidProbes(bool wide)
	{
		var (start, input, result) = Lower(wide ? "Roundsd2Positive" : "Roundss2Positive", wide, true, CpuFeature.None);
		var fractional = wide ? 0x3ff8000000000000ul : 0x3fc00000ul;
		var integral = wide ? 0x4000000000000000ul : 0x40000000ul;
		var snan = wide ? 0xfff0000000000123ul : 0xff800123ul;
		var quietBit = wide ? 0x0008000000000000ul : 0x00400000ul;
		ulong probe = 0;

		Evaluate(start, input, result, fractional, onProbe: value => probe = value);
		Assert.Equal(0x3fc00000ul, probe);
		Evaluate(start, input, result, integral, onProbe: value => probe = value);
		Assert.Equal(0ul, probe);
		Evaluate(start, input, result, 1, 0x40, value => probe = value);
		Assert.Equal(0ul, probe);
		Assert.Equal(snan | quietBit, Evaluate(start, input, result, snan, onProbe: value => probe = value));
		Assert.Equal(0x7fc00000ul, probe);
		Assert.Equal(snan | quietBit, Evaluate(start, input, result, snan | quietBit, onProbe: value => probe = value));
		Assert.Equal(0ul, probe);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void BlsrFallbackHandlesZeroAndBitPatterns(bool wide)
	{
		var (start, input, result) = Lower(wide ? "Blsr64" : "Blsr32", wide, false, CpuFeature.None);
		foreach (var value in new[] { 0ul, 1ul, 2ul, 3ul, uint.MaxValue, ulong.MaxValue, 0x8000000000000000ul })
		{
			var expected = unchecked(value & (value - 1));
			Assert.Equal(wide ? expected : (uint)expected, Evaluate(start, input, result, value));
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void RemainderFallbackDoesNotEmitSse41(bool wide)
	{
		var registers = new VirtualRegisters(false);
		var result = wide ? registers.AllocateR8() : registers.AllocateR4();
		var left = wide ? registers.AllocateR8() : registers.AllocateR4();
		var right = wide ? registers.AllocateR8() : registers.AllocateR4();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(wide ? IR.DivR8 : IR.DivR4, result, left, right);
		var start = context.Node;
		var compiler = (Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Framework.Compiler));
		var transform = new Transform { LocalStack = new LocalStack(false) };
		typeof(Transform).GetProperty(nameof(Transform.Compiler)).SetValue(transform, compiler);
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		var handler = typeof(X64).Assembly.GetType("Mosa.Compiler.x64.Intrinsic.IntrinsicMethods").GetMethod("Remainder", BindingFlags.NonPublic | BindingFlags.Static);
		handler.Invoke(null, [context, transform]);

		Assert.Same(wide ? X64.Divsd : X64.Divss, start.Instruction);
		for (var node = start; !node.IsBlockEndInstruction; node = node.Next)
		{
			Assert.NotSame(X64.Roundsd, node.Instruction);
			Assert.NotSame(X64.Roundss, node.Instruction);
		}

		Assert.Same(wide ? X64.Subsd : X64.Subss, context.Instruction);
	}

	[Fact]
	public void GeneratedBmiRulesHaveFeatureRequirements()
	{
		_ = new Stages.OptimizationStage();
		var rules = Transforms.Optimizations.Auto.AutoTransforms.List;
		var bmi1 = rules.Where(rule => rule.GetType().Name.Contains("ToBlsi") || rule.GetType().Name.Contains("ToBlsr") || rule.GetType().Name.Contains("ToAndN")).ToArray();
		var bmi2 = rules.Where(rule => rule.GetType().Name.Contains("ToShlx") || rule.GetType().Name.Contains("ToShrx") || rule.GetType().Name.Contains("ToSarx")).ToArray();
		Assert.Equal(20, bmi1.Length);
		Assert.Equal(6, bmi2.Length);
		Assert.All(bmi1, rule => Assert.True(CpuFeatures.Contains(rule.EffectiveRequiredFeatures, CpuFeature.Bmi1)));
		Assert.All(bmi2, rule => Assert.True(CpuFeatures.Contains(rule.EffectiveRequiredFeatures, CpuFeature.Bmi2)));
		Assert.Equal(CpuFeature.Bmi1, Transforms.Optimizations.Manual.Rewrite.And32Shr32ToBextr32.Instance.EffectiveRequiredFeatures);
		Assert.Equal(CpuFeature.Bmi1, Transforms.Optimizations.Manual.Rewrite.And64Shr64ToBextr64.Instance.EffectiveRequiredFeatures);
	}

	[Theory]
	[InlineData("Popcnt32", false, false, CpuFeature.Popcnt)]
	[InlineData("Lzcnt64", true, false, CpuFeature.Bmi1)]
	[InlineData("Tzcnt32", false, false, CpuFeature.Bmi1)]
	[InlineData("Roundsd2Negative", true, true, CpuFeature.Sse41)]
	[InlineData("Roundss2Positive", false, true, CpuFeature.Sse41)]
	public void AvailableFeatureKeepsNativeInstruction(string name, bool wide, bool floating, CpuFeature feature)
	{
		var (start, _, _) = Lower(name, wide, floating, feature);
		Assert.Same(name.StartsWith("Popcnt") ? X64.Popcnt32 : name.StartsWith("Lzcnt") ? X64.Lzcnt64 : name.StartsWith("Tzcnt") ? X64.Tzcnt32 : wide ? X64.Roundsd : X64.Roundss, start.Instruction);
		Assert.True(start.Next.IsBlockEndInstruction);
	}
}
