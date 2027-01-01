// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64IndexedLoadEncodingTests
{
	public static IEnumerable<object[]> RegisterCases()
	{
		foreach (var destination in new[] { 0, 7, 8, 15 })
			foreach (var address in new[] { 0, 4, 5, 7, 8, 12, 13, 15 })
				foreach (var index in new[] { 0, 4, 7, 8, 12, 15 })
					if (address != 4 || index != 4)
						yield return [destination, address, index];
	}

	[Theory]
	[MemberData(nameof(RegisterCases))]
	public void IndexedLoadsExtendBaseIndexAndDestinationIndependently(int destination, int address, int index)
	{
		var registers = new PhysicalRegisters(false);
		var result32 = registers.Allocate32(Register(destination));
		var result64 = registers.Allocate64(Register(destination));
		var resultFloat = registers.AllocateR8(FloatRegister(destination));
		var baseRegister = registers.Allocate64(Register(address));
		var indexRegister = registers.Allocate64(Register(index));
		Check(X64.MovapsLoad, resultFloat, baseRegister, indexRegister, false, [0x0F, 0x28], destination, address, index);
		Check(X64.MovzxLoad8, result32, baseRegister, indexRegister, false, [0x0F, 0xB6], destination, address, index);
		Check(X64.MovzxLoad16, result32, baseRegister, indexRegister, false, [0x0F, 0xB7], destination, address, index);
		Check(X64.MovzxLoad32, result64, baseRegister, indexRegister, false, [0x8B], destination, address, index);
		Check(X64.MovsxLoad8, result32, baseRegister, indexRegister, false, [0x0F, 0xBE], destination, address, index);
		Check(X64.MovsxLoad16, result32, baseRegister, indexRegister, false, [0x0F, 0xBF], destination, address, index);
		Check(X64.MovsxLoad32, result64, baseRegister, indexRegister, true, [0x63], destination, address, index);
		Check(X64.MovLoad32, result32, baseRegister, indexRegister, false, [0x8B], destination, address, index);
		Check(X64.MovLoad64, result64, baseRegister, indexRegister, true, [0x8B], destination, address, index);
	}

	public static IEnumerable<object[]> DisplacementCases()
	{
		foreach (var address in new[] { 4, 5, 12, 13 })
			foreach (var displacement in new[] { 0, 1, -1, 127, 128, -128, -129 })
				yield return [address, displacement];
	}

	[Theory]
	[MemberData(nameof(DisplacementCases))]
	public void LoadsEncodeStackAndFrameBasesWithDisplacements(int addressCode, int displacement)
	{
		var registers = new PhysicalRegisters(false);
		var result32 = registers.Allocate32(CPURegister.R9);
		var result64 = registers.Allocate64(CPURegister.R9);
		var resultFloat = registers.AllocateR8(CPURegister.XMM9);
		var address = registers.Allocate64(Register(addressCode));
		var offset = Operand.CreateConstant32(displacement);
		Check(X64.MovapsLoad, resultFloat, address, offset, false, [0x0F, 0x28], 9, addressCode, 0, displacement);
		Check(X64.MovzxLoad8, result32, address, offset, false, [0x0F, 0xB6], 9, addressCode, 0, displacement);
		Check(X64.MovzxLoad16, result32, address, offset, false, [0x0F, 0xB7], 9, addressCode, 0, displacement);
		Check(X64.MovLoad32, result32, address, offset, false, [0x8B], 9, addressCode, 0, displacement);
		Check(X64.MovsxLoad32, result64, address, offset, true, [0x63], 9, addressCode, 0, displacement);
		Check(X64.MovLoad64, result64, address, offset, true, [0x8B], 9, addressCode, 0, displacement);
	}

	[Fact]
	public void MovapsLoadIsAnIndependentMemoryRead()
	{
		Assert.True(X64.MovapsLoad.IsMemoryRead);
		Assert.False(X64.MovapsLoad.IsMemoryWrite);
	}

	private static PhysicalRegister FloatRegister(int code) => code switch
	{
		0 => CPURegister.XMM0,
		7 => CPURegister.XMM7,
		8 => CPURegister.XMM8,
		15 => CPURegister.XMM15,
		_ => throw new ArgumentOutOfRangeException(nameof(code))
	};

	private static PhysicalRegister Register(int code) => code switch
	{
		0 => CPURegister.RAX,
		4 => CPURegister.RSP,
		5 => CPURegister.RBP,
		7 => CPURegister.RDI,
		8 => CPURegister.R8,
		12 => CPURegister.R12,
		13 => CPURegister.R13,
		_ => CPURegister.R15
	};

	private static void Check(BaseInstruction instruction, Operand result, Operand address, Operand index, bool rexW, byte[] opcode, int destinationCode, int addressCode, int indexCode, int? displacement = null)
	{
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(instruction, result, address, index);
		var expected = new List<byte>();
		var indexed = !displacement.HasValue;
		if (indexed && indexCode == 4)
			(addressCode, indexCode) = (indexCode, addressCode);
		var offset = displacement.GetValueOrDefault();
		var displacementSize = offset == 0 && (addressCode & 7) != 5 ? 0 : offset >= -128 && offset <= 127 ? 1 : 4;
		var sib = indexed || (addressCode & 7) == 4;
		var rex = (byte)(0x40 | (rexW ? 8 : 0) | (destinationCode >= 8 ? 4 : 0) | (indexed && indexCode >= 8 ? 2 : 0) | (addressCode >= 8 ? 1 : 0));
		if (rex != 0x40)
			expected.Add(rex);
		expected.AddRange(opcode);
		expected.Add((byte)((displacementSize == 0 ? 0 : displacementSize == 1 ? 0x40 : 0x80) | ((destinationCode & 7) << 3) | (sib ? 4 : addressCode & 7)));
		if (sib)
			expected.Add((byte)(((indexed ? indexCode & 7 : 4) << 3) | (addressCode & 7)));
		if (displacementSize == 1)
			expected.Add(unchecked((byte)offset));
		else if (displacementSize == 4)
			expected.AddRange(BitConverter.GetBytes(offset));

		using var stream = new MemoryStream();
		var encoder = new OpcodeEncoder(8);
		var linker = (MosaLinker)RuntimeHelpers.GetUninitializedObject(typeof(MosaLinker));
		_ = new CodeEmitter("test", linker, stream, encoder);
		node.Instruction.Emit(node, encoder);
		Assert.Equal(expected.ToArray(), stream.ToArray());
	}
}
