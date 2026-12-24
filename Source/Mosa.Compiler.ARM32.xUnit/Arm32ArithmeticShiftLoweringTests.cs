// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.ARM32.Instructions;
using Mosa.Compiler.ARM32.Transforms.BaseIR;
using Xunit;

namespace Mosa.Compiler.ARM32.xUnit;

public class Arm32ArithmeticShiftLoweringTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ConstantShiftsLowerToWordOperationsWithCorrectResults(bool useLongCount)
	{
		long[] values = [0, 1, -1, long.MinValue, long.MaxValue, 0x123456789ABCDEF, -0x123456789ABCDEF];

		for (var amount = -65; amount <= 128; amount++)
		{
			foreach (var value in values)
			{
				var actual = EvaluateLowering(value, amount, useLongCount);

				Assert.Equal(value >> amount, actual);
			}
		}
	}

	[Theory]
	[InlineData(1, 0xE1801082u)]
	[InlineData(31, 0xE1801F82u)]
	public void ShiftedRegisterOr_EncodesImmediateLsl(int shift, uint expected)
	{
		var registers = new PhysicalRegisters(true);
		var r0 = registers.Allocate32(CPURegister.R0);
		var r1 = registers.Allocate32(CPURegister.R1);
		var r2 = registers.Allocate32(CPURegister.R2);
		var node = new Node(OrrShiftedRegisterImmediate.Instance)
		{
			Result = r1,
			Operand1 = r0,
			Operand2 = r2,
			Operand3 = Operand.CreateConstant32(shift)
		};

		Assert.Equal(expected, ArmEncodingTestHelper.EmitWord(node));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(32)]
	public void ShiftedRegisterOr_RejectsOutOfRangeImmediateLsl(int shift)
	{
		var registers = new PhysicalRegisters(true);
		var r0 = registers.Allocate32(CPURegister.R0);
		var r1 = registers.Allocate32(CPURegister.R1);
		var r2 = registers.Allocate32(CPURegister.R2);
		var node = new Node(OrrShiftedRegisterImmediate.Instance)
		{
			Result = r1,
			Operand1 = r0,
			Operand2 = r2,
			Operand3 = Operand.CreateConstant32(shift)
		};

		Assert.Throws<Mosa.Compiler.Common.Exceptions.CompilerException>(() => ArmEncodingTestHelper.EmitWord(node));
	}

	private static long EvaluateLowering(long value, int amount, bool useLongCount)
	{
		var registers = new VirtualRegisters(true);
		var source = registers.Allocate64();
		var result = registers.Allocate64();
		var methodCompiler = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		typeof(MethodCompiler).GetField("<Is32BitPlatform>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(methodCompiler, true);
		typeof(MethodCompiler).GetField("<VirtualRegisters>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(methodCompiler, registers);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.MethodCompiler)).SetValue(transform, methodCompiler);
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		var count = useLongCount ? Operand.CreateConstant64(amount) : Operand.CreateConstant32(amount);
		context.SetInstruction(IR.ArithShiftRight64, result, source, count);
		var first = context.Node;

		ArithShiftRight64.Instance.Transform(context, transform);

		var words = new Dictionary<Operand, uint>();
		var shiftedOrCount = 0;
		var move32Count = 0;
		var to64Count = 0;
		ulong resultValue = 0;
		var resultProduced = false;

		for (var node = first; !node.IsBlockEndInstruction; node = node.Next)
		{
			if (node.Instruction == IR.Move64)
			{
				Assert.Same(source, node.Operand1);
				Assert.Same(result, node.Result);
				resultValue = (ulong)value;
				resultProduced = true;
			}
			else if (node.Instruction == IR.GetHigh32)
			{
				Assert.Same(source, node.Operand1);
				words[node.Result] = (uint)((ulong)value >> 32);
			}
			else if (node.Instruction == IR.GetLow32)
			{
				Assert.Same(source, node.Operand1);
				words[node.Result] = (uint)value;
			}
			else if (node.Instruction == IR.ShiftRight32)
			{
				words[node.Result] = words[node.Operand1] >> (int)node.Operand2.ConstantUnsigned32;
			}
			else if (node.Instruction == OrrShiftedRegisterImmediate.Instance)
			{
				shiftedOrCount++;
				words[node.Result] = words[node.Operand1] | (words[node.Operand2] << (int)node.Operand3.ConstantUnsigned32);
			}
			else if (node.Instruction == IR.ArithShiftRight32)
			{
				words[node.Result] = (uint)((int)words[node.Operand1] >> (int)node.Operand2.ConstantUnsigned32);
			}
			else if (node.Instruction == IR.Move32)
			{
				move32Count++;
				words[node.Result] = words[node.Operand1];
			}
			else if (node.Instruction == IR.To64)
			{
				Assert.Same(result, node.Result);
				to64Count++;
				resultValue = words[node.Operand1] | ((ulong)words[node.Operand2] << 32);
				resultProduced = true;
			}
			else
			{
				Assert.Fail($"Unexpected instruction: {node.Instruction}");
			}
		}

		if (result.Low != null && words.ContainsKey(result.Low) && words.ContainsKey(result.High))
		{
			resultValue = words[result.Low] | ((ulong)words[result.High] << 32);
			resultProduced = true;
		}

		var effectiveShift = amount & 63;
		Assert.Equal(effectiveShift is > 0 and < 32 ? 1 : 0, shiftedOrCount);
		Assert.Equal(0, move32Count);
		Assert.Equal(effectiveShift == 0 ? 0 : 1, to64Count);
		Assert.True(resultProduced);
		return (long)resultValue;
	}
}
