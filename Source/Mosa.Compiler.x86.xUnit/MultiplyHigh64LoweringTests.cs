// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.x86.Transforms.BaseIR;
using Xunit;

namespace Mosa.Compiler.x86.xUnit;

public sealed class MultiplyHigh64LoweringTests
{
	[Fact]
	public void LoweringMatchesFullWidthProduct()
	{
		var random = new Random(826);
		ulong[] boundaries = [0, 1, uint.MaxValue, 1UL << 32, 0xFFFFFFFF00000000UL, 1UL << 63, ulong.MaxValue];

		foreach (var left in boundaries)
			foreach (var right in boundaries)
				Assert.Equal((ulong)(((UInt128)left * right) >> 64), Evaluate(left, right));

		for (var index = 0; index < 2048; index++)
		{
			var left = (ulong)random.NextInt64() | ((ulong)random.Next(2) << 63);
			var right = (ulong)random.NextInt64() | ((ulong)random.Next(2) << 63);

			Assert.Equal((ulong)(((UInt128)left * right) >> 64), Evaluate(left, right));
		}
	}

	private static ulong Evaluate(ulong left, ulong right)
	{
		var registers = new VirtualRegisters(true);
		var result = registers.Allocate64();
		var operand1 = registers.Allocate64();
		var operand2 = registers.Allocate64();
		var method = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		var transform = new Transform();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);

		typeof(MethodCompiler).GetField("<Is32BitPlatform>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(method, true);
		typeof(MethodCompiler).GetField("<VirtualRegisters>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(method, registers);
		typeof(Transform).GetProperty(nameof(Transform.MethodCompiler)).SetValue(transform, method);
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		context.SetInstruction(IR.MulHu64, result, operand1, operand2);
		var first = context.Node;

		MulHu64.Instance.Transform(context, transform);

		var values = new Dictionary<Operand, uint>
		{
			[operand1.Low] = (uint)left,
			[operand1.High] = (uint)(left >> 32),
			[operand2.Low] = (uint)right,
			[operand2.High] = (uint)(right >> 32)
		};
		var carry = false;

		uint Read(Operand operand)
		{
			if (operand.IsResolvedConstant)
				return operand.ConstantUnsigned32;

			Assert.True(values.TryGetValue(operand, out var value), $"Read of undefined register: {operand}");
			return value;
		}

		for (var node = first; !node.IsBlockEndInstruction; node = node.Next)
		{
			if (node.Instruction == X86.Mul32)
			{
				var product = (ulong)Read(node.Operand1) * Read(node.Operand2);
				values[node.Result] = (uint)product;
				values[node.Result2] = (uint)(product >> 32);
			}
			else if (node.Instruction == X86.Add32 || node.Instruction == X86.Adc32)
			{
				var sum = (ulong)Read(node.Operand1) + Read(node.Operand2) + (node.Instruction == X86.Adc32 && carry ? 1UL : 0UL);
				values[node.Result] = (uint)sum;
				carry = sum > uint.MaxValue;
			}
			else if (node.Instruction == X86.Setcc)
			{
				Assert.Equal(ConditionCode.Carry, node.ConditionCode);
				values[node.Result] = carry ? 1u : 0u;
			}
			else if (node.Instruction == X86.Movzx8To32)
			{
				values[node.Result] = Read(node.Operand1) & 0xFF;
			}
			else
			{
				throw new InvalidOperationException($"Unexpected instruction: {node.Instruction}");
			}
		}

		return values[result.Low] | ((ulong)values[result.High] << 32);
	}
}
