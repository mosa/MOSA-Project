// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64ShiftEncodingTests
{
	public static IEnumerable<object[]> ShiftCases()
	{
		foreach (var is64Bit in new[] { false, true })
			foreach (var operation in new[] { 0, 1, 2, 3 })
				foreach (var register in new[] { 0, 1, 7, 8, 9, 15 })
					foreach (var count in new[] { 0, 1, 2, 12, 31, 32, 63, 64, 255, -1 })
						yield return [is64Bit, operation, register, count];
	}

	[Theory]
	[MemberData(nameof(ShiftCases))]
	public void ShiftsEncodeDestinationInRexBAndPreserveOperandWidth(bool is64Bit, int operation, int register, int count)
	{
		var registers = new PhysicalRegisters(false);
		var cpu = register switch
		{
			0 => CPURegister.RAX,
			1 => CPURegister.RCX,
			7 => CPURegister.RDI,
			8 => CPURegister.R8,
			9 => CPURegister.R9,
			_ => CPURegister.R15
		};
		var destination = is64Bit ? registers.Allocate64(cpu) : registers.Allocate32(cpu);
		var instruction = operation switch
		{
			0 => is64Bit ? X64.Shl64 : X64.Shl32,
			1 => is64Bit ? X64.Shr64 : X64.Shr32,
			2 => is64Bit ? X64.Sar64 : X64.Sar32,
			_ => is64Bit ? X64.Rcr64 : X64.Rcr32
		};
		var extension = operation switch { 0 => 4, 1 => 5, 2 => 7, _ => 3 };
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(instruction, destination, destination, Operand.CreateConstant32(count));
		var expected = new List<byte>();
		if (is64Bit || register >= 8)
			expected.Add((byte)(0x40 | (is64Bit ? 8 : 0) | (register >= 8 ? 1 : 0)));
		expected.Add(count == 1 ? (byte)0xD1 : (byte)0xC1);
		expected.Add((byte)(0xC0 | (extension << 3) | (register & 7)));
		if (count != 1)
			expected.Add(unchecked((byte)count));
		Assert.Equal(expected.ToArray(), Encode(node));

		var cl = registers.Allocate32(CPURegister.RCX);
		node.SetInstruction(instruction, destination, destination, cl);
		expected.RemoveRange(expected.Count - (count == 1 ? 2 : 3), count == 1 ? 2 : 3);
		expected.Add(0xD3);
		expected.Add((byte)(0xC0 | (extension << 3) | (register & 7)));
		Assert.Equal(expected.ToArray(), Encode(node));
	}

	private static byte[] Encode(Node node)
	{
		using var stream = new MemoryStream();
		var encoder = new OpcodeEncoder(8);
		var linker = (MosaLinker)RuntimeHelpers.GetUninitializedObject(typeof(MosaLinker));
		_ = new CodeEmitter("test", linker, stream, encoder);
		node.Instruction.Emit(node, encoder);
		return stream.ToArray();
	}
}
