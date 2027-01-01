// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64Store8EncodingTests
{
	private static readonly PhysicalRegister[] Registers =
	[
		CPURegister.RAX, CPURegister.RCX, CPURegister.RDX, CPURegister.RBX,
		CPURegister.RSP, CPURegister.RBP, CPURegister.RSI, CPURegister.RDI,
		CPURegister.R8, CPURegister.R9, CPURegister.R10, CPURegister.R11,
		CPURegister.R12, CPURegister.R13, CPURegister.R14, CPURegister.R15
	];

	public static IEnumerable<object[]> DisplacementCases()
	{
		for (var address = 0; address < 16; address++)
			foreach (var displacement in new[] { int.MinValue, -129, -128, -1, 0, 1, 127, 128, int.MaxValue })
				yield return [address, displacement];
	}

	[Theory]
	[MemberData(nameof(DisplacementCases))]
	public void StoresEncodeBaseDisplacementAndValue(int addressCode, int displacement)
	{
		var registers = new PhysicalRegisters(false);
		var address = registers.Allocate64(Registers[addressCode]);
		var offset = Operand.CreateConstant32(displacement);
		for (var valueCode = -1; valueCode < 16; valueCode++)
		{
			var constant = valueCode < 0;
			var value = constant ? Operand.CreateConstant32(0xAB) : registers.Allocate32(Registers[valueCode]);
			var node = new BasicBlocks().CreateBlock().AfterFirst;
			node.SetInstruction(X64.MovStore8, null, address, offset, value);
			var size = displacement == 0 && (addressCode & 7) != 5 ? 0 : displacement is >= -128 and <= 127 ? 1 : 4;
			var sib = (addressCode & 7) == 4;
			var rex = (byte)(0x40 | (addressCode >> 3) | (constant ? 0 : (valueCode >> 3) << 2));
			var expected = new List<byte>();
			if (!constant || rex != 0x40)
				expected.Add(rex);
			expected.Add(constant ? (byte)0xC6 : (byte)0x88);
			expected.Add((byte)((size == 0 ? 0 : size == 1 ? 0x40 : 0x80) | (constant ? 0 : (valueCode & 7) << 3) | (sib ? 4 : addressCode & 7)));
			if (sib)
				expected.Add(0x24);
			if (size == 1)
				expected.Add(unchecked((byte)displacement));
			else if (size == 4)
				expected.AddRange(BitConverter.GetBytes(displacement));
			if (constant)
				expected.Add(0xAB);
			Assert.Equal(expected.ToArray(), Encode(node));
		}
	}

	public static IEnumerable<object[]> IndexedCases()
	{
		for (var address = 0; address < 16; address++)
			for (var index = 0; index < 16; index++)
				yield return [address, index];
	}

	[Theory]
	[MemberData(nameof(IndexedCases))]
	public void StoresEncodeBaseIndexAndValue(int addressCode, int indexCode)
	{
		var registers = new PhysicalRegisters(false);
		for (var valueCode = -1; valueCode < 16; valueCode++)
		{
			var constant = valueCode < 0;
			var value = constant ? Operand.CreateConstant32(0xAB) : registers.Allocate32(Registers[valueCode]);
			var node = new BasicBlocks().CreateBlock().AfterFirst;
			node.SetInstruction(X64.MovStore8, null, registers.Allocate64(Registers[addressCode]), registers.Allocate64(Registers[indexCode]), value);
			if (addressCode == 4 && indexCode == 4)
			{
				Assert.Throws<CompilerException>(() => Encode(node));
				continue;
			}
			var baseCode = indexCode == 4 ? indexCode : addressCode;
			var actualIndexCode = indexCode == 4 ? addressCode : indexCode;
			var needsDisplacement = (baseCode & 7) == 5;
			var rex = (byte)(0x40 | (baseCode >> 3) | ((actualIndexCode >> 3) << 1) | (constant ? 0 : (valueCode >> 3) << 2));
			var expected = new List<byte>();
			if (!constant || rex != 0x40)
				expected.Add(rex);
			expected.Add(constant ? (byte)0xC6 : (byte)0x88);
			expected.Add((byte)((needsDisplacement ? 0x40 : 0) | (constant ? 0 : (valueCode & 7) << 3) | 4));
			expected.Add((byte)(((actualIndexCode & 7) << 3) | (baseCode & 7)));
			if (needsDisplacement)
				expected.Add(0);
			if (constant)
				expected.Add(0xAB);
			Assert.Equal(expected.ToArray(), Encode(node));
		}
	}

	[Theory]
	[InlineData(0)]
	[InlineData(0x20)]
	public void StoresEncodeAbsoluteAddress(int offset)
	{
		var registers = new PhysicalRegisters(false);
		for (var valueCode = -1; valueCode < 16; valueCode++)
		{
			var constant = valueCode < 0;
			var value = constant ? Operand.CreateConstant32(0xAB) : registers.Allocate32(Registers[valueCode]);
			var node = new BasicBlocks().CreateBlock().AfterFirst;
			node.SetInstruction(X64.MovStore8, null, Operand.CreateConstant32(0x12345600), Operand.CreateConstant32(offset), value);
			var expected = new List<byte>();
			if (!constant)
				expected.Add((byte)(0x40 | ((valueCode >> 3) << 2)));
			expected.Add(constant ? (byte)0xC6 : (byte)0x88);
			expected.Add((byte)((constant ? 0 : (valueCode & 7) << 3) | 4));
			expected.Add(0x25);
			expected.AddRange(BitConverter.GetBytes(0x12345600 + offset));
			if (constant)
				expected.Add(0xAB);
			Assert.Equal(expected.ToArray(), Encode(node));
		}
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
