// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.ARM32.Transforms.BaseIR;
using Xunit;

namespace Mosa.Compiler.ARM32.xUnit;

public class LogicalShiftLoweringTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void VariableShiftRight64DefinesResultForAllCounts(bool useLongCount)
	{
		ulong[] values = [0, 1, ulong.MaxValue, 0x8000000000000000ul, 0x123456789ABCDEF0ul, 0xFFFFFFFF00000000ul];
		int[] counts = [0, 1, 15, 31, 32, 33, 63, 64, 65, 127, 128, 255, 256, -1, -32, int.MinValue];

		foreach (var value in values)
			foreach (var count in counts)
				Assert.Equal(value >> count, EvaluateLowering(value, count, useLongCount));
	}

	private static ulong EvaluateLowering(ulong value, int amount, bool useLongCount)
	{
		var registers = new VirtualRegisters(true);
		var source = registers.Allocate64();
		var result = registers.Allocate64();
		var count = useLongCount ? registers.Allocate64() : registers.Allocate32();
		var method = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		typeof(MethodCompiler).GetField("<Is32BitPlatform>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(method, true);
		typeof(MethodCompiler).GetField("<VirtualRegisters>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(method, registers);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.MethodCompiler)).SetValue(transform, method);
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(IR.ShiftRight64, result, source, count);
		var first = context.Node;

		ShiftRight64.Instance.Transform(context, transform);

		var values = new Dictionary<Operand, uint>
		{
			[source.Low] = (uint)value,
			[source.High] = (uint)(value >> 32),
			[useLongCount ? count.Low : count] = (uint)amount
		};
		var negative = false;

		uint Read(Operand operand)
		{
			if (operand.IsResolvedConstant)
				return operand.ConstantUnsigned32;
			Assert.True(values.TryGetValue(operand, out var word), $"Read of undefined register: {operand}");
			return word;
		}

		for (var node = first; !node.IsBlockEndInstruction; node = node.Next)
		{
			if (node.ConditionCode == ConditionCode.Positive && negative)
				continue;

			Assert.True(node.ConditionCode is ConditionCode.Always or ConditionCode.Undefined or ConditionCode.Positive);
			uint output;
			if (node.Instruction == ARM32.Mov)
				output = Read(node.Operand1);
			else if (node.Instruction == ARM32.And)
				output = Read(node.Operand1) & Read(node.Operand2);
			else if (node.Instruction == ARM32.Rsb)
				output = unchecked(Read(node.Operand2) - Read(node.Operand1));
			else if (node.Instruction == ARM32.Sub)
			{
				output = unchecked(Read(node.Operand1) - Read(node.Operand2));
				if (node.Options.HasFlag(InstructionOption.SetFlags))
					negative = (output & 0x80000000u) != 0;
			}
			else if (node.Instruction == ARM32.Lsr || node.Instruction == ARM32.Lsl)
			{
				var shift = (int)(Read(node.Operand2) & 255);
				var input = Read(node.Operand1);
				output = shift >= 32 ? 0u : node.Instruction == ARM32.Lsr ? input >> shift : input << shift;
			}
			else if (node.Instruction == ARM32.Orr)
				output = Read(node.Operand1) | Read(node.Operand2);
			else
				throw new InvalidOperationException($"Unexpected instruction: {node.Instruction}");

			values[node.Result] = output;
		}

		return values[result.Low] | ((ulong)values[result.High] << 32);
	}
}
