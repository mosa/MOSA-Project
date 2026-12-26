// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM32;
using Xunit;
using A32 = Mosa.Compiler.ARM32.ARM32;

namespace Mosa.Compiler.ARM32.xUnit;

public class ImmediateShiftEncodingTests
{
	[Fact]
	public void ZeroRightShiftsEncodeAsUnshiftedMove()
	{
		var registers = new PhysicalRegisters(true);
		var result = registers.Allocate32(CPURegister.R1);
		var input = registers.Allocate32(CPURegister.R2);

		foreach (var instruction in new[] { A32.Lsr, A32.Asr, A32.Ror })
		{
			var node = new Node(instruction, result, input, Operand.Constant32_0) { ConditionCode = ConditionCode.Always };
			Assert.Equal(0xE1A01002u, EncodingTestHelper.EmitWord(node));
			node.IsSetFlags = true;
			node.ConditionCode = ConditionCode.Equal;
			Assert.Equal(0x01B01002u, EncodingTestHelper.EmitWord(node));
		}
	}

	[Theory]
	[InlineData(1)]
	[InlineData(31)]
	public void NonzeroRightShiftsRetainTheirShiftType(int amount)
	{
		var registers = new PhysicalRegisters(true);
		var result = registers.Allocate32(CPURegister.R1);
		var input = registers.Allocate32(CPURegister.R2);
		var instructions = new[] { A32.Lsr, A32.Asr, A32.Ror };

		for (var index = 0; index < instructions.Length; index++)
		{
			var node = new Node(instructions[index], result, input, Operand.CreateConstant32(amount)) { ConditionCode = ConditionCode.Always };
			var expected = 0xE1A01002u | ((uint)amount << 7) | ((uint)(index + 1) << 5);
			Assert.Equal(expected, EncodingTestHelper.EmitWord(node));
		}
	}
}
