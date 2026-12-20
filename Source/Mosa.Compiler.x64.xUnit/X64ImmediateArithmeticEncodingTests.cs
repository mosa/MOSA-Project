// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64ImmediateArithmeticEncodingTests
{
	public static IEnumerable<object[]> RegisterCases()
	{
		for (var code = 0; code < 16; code++)
			foreach (var is64Bit in new[] { false, true })
				foreach (var immediate in new[] { 0, 8, -1, int.MinValue, int.MaxValue })
					yield return [code, is64Bit, immediate];
	}

	[Theory]
	[MemberData(nameof(RegisterCases))]
	public void ImmediateArithmeticExtendsTheRmRegister(int code, bool is64Bit, int immediate)
	{
		PhysicalRegister[] registers =
		[
			CPURegister.RAX, CPURegister.RCX, CPURegister.RDX, CPURegister.RBX,
			CPURegister.RSP, CPURegister.RBP, CPURegister.RSI, CPURegister.RDI,
			CPURegister.R8, CPURegister.R9, CPURegister.R10, CPURegister.R11,
			CPURegister.R12, CPURegister.R13, CPURegister.R14, CPURegister.R15
		];
		BaseInstruction[] instructions = is64Bit
			? [X64.Add64, X64.Or64, X64.Adc64, X64.Sbb64, X64.And64, X64.Sub64, X64.Xor64]
			: [X64.Add32, X64.Or32, X64.Adc32, X64.Sbb32, X64.And32, X64.Sub32, X64.Xor32];
		var physicalRegisters = new PhysicalRegisters(false);
		var register = is64Bit ? physicalRegisters.Allocate64(registers[code]) : physicalRegisters.Allocate32(registers[code]);
		var constant = Operand.CreateConstant32(immediate);
		for (var group = 0; group < instructions.Length; group++)
		{
			var node = new BasicBlocks().CreateBlock().AfterFirst;
			node.SetInstruction(instructions[group], register, register, constant);
			var expected = new List<byte>();
			var rex = (byte)(0x40 | (is64Bit ? 8 : 0) | (code >= 8 ? 1 : 0));
			if (rex != 0x40)
				expected.Add(rex);
			expected.Add(0x81);
			expected.Add((byte)(0xC0 | (group << 3) | (code & 7)));
			expected.AddRange(BitConverter.GetBytes(immediate));

			using var stream = new MemoryStream();
			var encoder = new OpcodeEncoder(8);
			var linker = (MosaLinker)RuntimeHelpers.GetUninitializedObject(typeof(MosaLinker));
			_ = new CodeEmitter("test", linker, stream, encoder);
			node.Instruction.Emit(node, encoder);
			Assert.Equal(expected.ToArray(), stream.ToArray());
		}
	}
}
