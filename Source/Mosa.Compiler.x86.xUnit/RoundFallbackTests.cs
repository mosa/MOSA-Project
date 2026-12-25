// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Xunit;

namespace Mosa.Compiler.x86.xUnit;

public class RoundFallbackTests
{
	[Theory]
	[InlineData(false, -1, false)]
	[InlineData(false, 1, false)]
	[InlineData(true, -1, false)]
	[InlineData(true, 1, false)]
	[InlineData(false, 0, false)]
	[InlineData(true, 0, false)]
	[InlineData(false, -1, true)]
	[InlineData(false, 1, true)]
	[InlineData(true, -1, true)]
	[InlineData(true, 1, true)]
	[InlineData(false, 0, true)]
	[InlineData(true, 0, true)]
	public void SoftwareRoundingPreservesScalarValues(bool wide, int direction, bool daz)
	{
		var registers = new VirtualRegisters(true);
		var input = wide ? registers.AllocateR8() : registers.AllocateR4();
		var result = wide ? registers.AllocateR8() : registers.AllocateR4();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(wide ? IR.MoveR8 : IR.MoveR4, result, input);
		var first = context.Node;
		var transform = new Transform { LocalStack = new LocalStack(true) };
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		var handler = typeof(X86).Assembly.GetType("Mosa.Compiler.x86.Intrinsic.IntrinsicMethods").GetMethod("RoundFallback", BindingFlags.Static | BindingFlags.NonPublic);
		handler.Invoke(null, [context, transform, result, input, wide, direction, false]);
		var last = context.Node;
		var samples = new List<double> { 0.0, -0.0, double.Epsilon, -double.Epsilon, float.Epsilon, -float.Epsilon,
			0.25, -0.25, 0.75, -0.75, 1, -1, 1.25, -1.25, 2.75, -2.75,
			2147483648.5, -2147483648.5, 4503599627370495.5, -4503599627370495.5,
			double.MaxValue, -double.MaxValue, double.PositiveInfinity, double.NegativeInfinity, double.NaN,
			BitConverter.UInt64BitsToDouble(0x7FF0000000000001), BitConverter.UInt64BitsToDouble(0xFFF0000000000001) };
		var random = new Random(2345);
		for (var i = 0; i < 256; i++)
			samples.Add((random.NextDouble() - 0.5) * Math.Pow(2, random.Next(-150, 1024)));

		foreach (var sample in samples)
		{
			var value = wide ? sample : (float)sample;
			var inputBits = wide ? BitConverter.DoubleToUInt64Bits(value) : BitConverter.SingleToUInt32Bits((float)value);
			var sampleBits = BitConverter.DoubleToUInt64Bits(sample);
			if (!wide && (sampleBits & 0x7FFFFFFFFFFFFFFF) == 0x7FF0000000000001)
				inputBits = 0x7F800001 | ((sampleBits >> 32) & 0x80000000);
			var state = new Dictionary<Operand, ulong> { [input] = inputBits };
			uint exceptions = 0;
			for (var node = first; ; node = node.Next)
			{
				Assert.NotSame(X86.Roundsd, node.Instruction);
				Assert.NotSame(X86.Roundss, node.Instruction);
				Assert.NotSame(X86.Pextrd32, node.Instruction);
				Assert.NotSame(X86.Pinsrd32, node.Instruction);
				if (node.Instruction == IR.AddressOf)
				{
					state[node.Result] = 0;
					continue;
				}
				if (node.Instruction.GetType().Name == "StoreMxcsr") continue;
				ulong Read(Operand operand) => operand.IsResolvedConstant ? operand.ConstantUnsigned64 : state[operand];
				var a = Read(node.Operand1);
				var b = node.OperandCount > 1 ? Read(node.Operand2) : 0;
				ulong output;
				var instruction = node.Instruction;
				if (instruction == X86.MovLoad32) output = daz ? 0x40ul : 0;
				else if (instruction.GetType().Name == "ConvertExceptionProbe")
				{
					Assert.Contains((uint)a, new uint[] { 0, 0x3FC00000, 0x7FC00000 });
					exceptions |= a == 0x3FC00000 ? 0x20u : a == 0x7FC00000 ? 1u : 0;
					output = 0;
				}
				else if (instruction == IR.MoveR8 || instruction == IR.MoveR4 || instruction == X86.Movsd) output = a;
				else if (instruction == X86.Movdi32ss || instruction == X86.Movdssi32 || instruction == IR.GetLow32) output = (uint)a;
				else if (instruction == IR.GetHigh32) output = a >> 32;
				else if (instruction == IR.To64) output = (uint)a | (b << 32);
				else if (instruction == IR.ZeroExtend32x64) output = (uint)a;
				else if (instruction.GetType().Name == "ShuffleDwords") output = a >> 32;
				else if (instruction.GetType().Name == "UnpackLowDwords") output = (uint)a | (b << 32);
				else if (instruction == IR.And64) output = a & b;
				else if (instruction == IR.Or64) output = a | b;
				else if (instruction == IR.Xor64) output = a ^ b;
				else if (instruction == IR.Add64) output = unchecked(a + b);
				else if (instruction == IR.Sub64) output = unchecked(a - b);
				else if (instruction == IR.ShiftLeft64) output = a << ((int)b & 63);
				else if (instruction == IR.ShiftRight64) output = a >> ((int)b & 63);
				else if (instruction == IR.Compare64x64)
				{
					var predicate = node.ConditionCode switch
					{
						ConditionCode.Equal => a == b,
						ConditionCode.NotEqual => a != b,
						ConditionCode.UnsignedLess => a < b,
						ConditionCode.UnsignedGreaterOrEqual => a >= b,
						_ => throw new InvalidOperationException()
					};
					output = predicate ? 1ul : 0;
				}
				else throw new InvalidOperationException(instruction.ToString());
				state[node.Result] = output;
				if (node == last) break;
			}

			var exponentMask = wide ? 0x7FF0000000000000ul : 0x7F800000ul;
			var quietMask = wide ? 0x8000000000000ul : 0x400000ul;
			var effective = daz && (inputBits & exponentMask) == 0 ? Math.CopySign(0, value) : value;
			var expected = direction < 0 ? Math.Floor(effective) : direction > 0 ? Math.Ceiling(effective) : Math.Truncate(effective);
			var signaling = double.IsNaN(value) && (inputBits & quietMask) == 0;
			var expectedExceptions = signaling ? 1u : double.IsFinite(effective) && effective != expected ? 0x20u : 0;
			Assert.Equal(expectedExceptions, exceptions);
			if (double.IsNaN(expected))
			{
				Assert.Equal(inputBits | quietMask, state[result]);
			}
			else
			{
				var expectedBits = wide ? BitConverter.DoubleToUInt64Bits(expected) : BitConverter.SingleToUInt32Bits((float)expected);
				Assert.Equal(expectedBits, state[result]);
			}
		}
	}

	[Theory]
	[InlineData("Roundsd2Negative", true)]
	[InlineData("Roundsd2Positive", true)]
	[InlineData("Roundss2Negative", false)]
	[InlineData("Roundss2Positive", false)]
	[InlineData("Remainder", true)]
	[InlineData("Remainder", false)]
	public void IntrinsicSuppressesRoundWithoutSse41(string name, bool wide)
	{
		var registers = new VirtualRegisters(true);
		Operand Allocate() => wide ? registers.AllocateR8() : registers.AllocateR4();
		var compiler = (Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Framework.Compiler));
		typeof(Framework.Compiler).GetField("<CpuFeatures>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(compiler, CpuFeature.None);
		var transform = new Transform { LocalStack = new LocalStack(true) };
		typeof(Transform).GetProperty(nameof(Transform.Compiler)).SetValue(transform, compiler);
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(wide ? IR.DivR8 : IR.DivR4, Allocate(), Allocate(), Allocate());
		var first = context.Node;
		var handler = typeof(X86).Assembly.GetType("Mosa.Compiler.x86.Intrinsic.IntrinsicMethods").GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
		handler.Invoke(null, [context, transform]);
		for (var node = first; ; node = node.Next)
		{
			Assert.NotSame(X86.Roundss, node.Instruction);
			Assert.NotSame(X86.Roundsd, node.Instruction);
			if (node == context.Node) break;
		}
	}
}
