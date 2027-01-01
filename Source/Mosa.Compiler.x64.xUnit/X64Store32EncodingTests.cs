// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64Store32EncodingTests
{
	private static readonly PhysicalRegister[] Registers =
	[
		CPURegister.RAX, CPURegister.RCX, CPURegister.RDX, CPURegister.RBX,
		CPURegister.RSP, CPURegister.RBP, CPURegister.RSI, CPURegister.RDI,
		CPURegister.R8, CPURegister.R9, CPURegister.R10, CPURegister.R11,
		CPURegister.R12, CPURegister.R13, CPURegister.R14, CPURegister.R15
	];

	[Fact]
	public void ByteStoreExtendsIndexedBaseRegister()
	{
		var registers = new PhysicalRegisters(false);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(X64.MovStore8, null, registers.Allocate64(CPURegister.R9),
			registers.Allocate64(CPURegister.RDI), registers.Allocate32(CPURegister.R8));
		Assert.Equal(new byte[] { 0x45, 0x88, 0x04, 0x39 }, Encode(node));
	}

	public static IEnumerable<object[]> IndexedCases()
	{
		for (var address = 0; address < 16; address++)
			for (var index = 0; index < 16; index++)
				yield return [address, index];
	}

	[Theory]
	[MemberData(nameof(IndexedCases))]
	public void IndexedStoreUsesEveryBaseIndexAndValue(int addressCode, int indexCode)
	{
		var registers = new PhysicalRegisters(false);
		var address = registers.Allocate64(Registers[addressCode]);
		var index = registers.Allocate64(Registers[indexCode]);
		for (var valueCode = 0; valueCode < 16; valueCode++)
		{
			var node = new BasicBlocks().CreateBlock().AfterFirst;
			node.SetInstruction(X64.MovStore32, null, address, index, registers.Allocate32(Registers[valueCode]));
			if (addressCode == 4 && indexCode == 4)
			{
				Assert.Throws<CompilerException>(() => Encode(node));
				continue;
			}
			var baseCode = indexCode == 4 ? indexCode : addressCode;
			var actualIndexCode = indexCode == 4 ? addressCode : indexCode;
			var needsDisplacement = (baseCode & 7) == 5;
			var rex = (byte)(0x40 | ((valueCode >> 3) << 2) | ((actualIndexCode >> 3) << 1) | (baseCode >> 3));
			var expected = new List<byte>();
			if (rex != 0x40)
				expected.Add(rex);
			expected.Add(0x89);
			expected.Add((byte)((needsDisplacement ? 0x40 : 0) | ((valueCode & 7) << 3) | 4));
			expected.Add((byte)(((actualIndexCode & 7) << 3) | (baseCode & 7)));
			if (needsDisplacement)
				expected.Add(0);
			Assert.Equal(expected.ToArray(), Encode(node));
		}
	}

	public static IEnumerable<object[]> DisplacementCases()
	{
		for (var address = 0; address < 16; address++)
			foreach (var displacement in new[] { int.MinValue, -129, -128, -1, 0, 1, 127, 128, int.MaxValue })
				yield return [address, displacement];
	}

	[Theory]
	[MemberData(nameof(DisplacementCases))]
	public void StoreUsesEveryBaseAndValueWithDisplacementBoundaries(int addressCode, int displacement)
	{
		var registers = new PhysicalRegisters(false);
		var address = registers.Allocate64(Registers[addressCode]);
		for (var valueCode = 0; valueCode < 16; valueCode++)
		{
			var node = new BasicBlocks().CreateBlock().AfterFirst;
			node.SetInstruction(X64.MovStore32, null, address, Operand.CreateConstant32(displacement), registers.Allocate32(Registers[valueCode]));
			var displacementSize = displacement == 0 && (addressCode & 7) != 5 ? 0 : displacement is >= -128 and <= 127 ? 1 : 4;
			var sib = (addressCode & 7) == 4;
			var rex = (byte)(0x40 | ((valueCode >> 3) << 2) | (addressCode >> 3));
			var expected = new List<byte>();
			if (rex != 0x40)
				expected.Add(rex);
			expected.Add(0x89);
			expected.Add((byte)((displacementSize == 0 ? 0 : displacementSize == 1 ? 0x40 : 0x80) | ((valueCode & 7) << 3) | (sib ? 4 : addressCode & 7)));
			if (sib)
				expected.Add((byte)(0x20 | (addressCode & 7)));
			if (displacementSize == 1)
				expected.Add(unchecked((byte)displacement));
			else if (displacementSize == 4)
				expected.AddRange(BitConverter.GetBytes(displacement));
			Assert.Equal(expected.ToArray(), Encode(node));
		}
	}

	[Theory]
	[MemberData(nameof(IndexedCases))]
	public void ImmediateStoresEncodeEveryBaseAndIndex(int addressCode, int indexCode)
	{
		var registers = new PhysicalRegisters(false);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(X64.MovStore32, null, registers.Allocate64(Registers[addressCode]),
			registers.Allocate64(Registers[indexCode]), Operand.CreateConstant32(-123));
		if (addressCode == 4 && indexCode == 4)
		{
			Assert.Throws<CompilerException>(() => Encode(node));
			return;
		}

		var baseCode = indexCode == 4 ? indexCode : addressCode;
		var actualIndexCode = indexCode == 4 ? addressCode : indexCode;
		var needsDisplacement = (baseCode & 7) == 5;
		var rex = (byte)(0x40 | ((actualIndexCode >> 3) << 1) | (baseCode >> 3));
		var expected = new List<byte>();
		if (rex != 0x40)
			expected.Add(rex);
		expected.Add(0xC7);
		expected.Add((byte)(needsDisplacement ? 0x44 : 0x04));
		expected.Add((byte)(((actualIndexCode & 7) << 3) | (baseCode & 7)));
		if (needsDisplacement)
			expected.Add(0);
		expected.AddRange(BitConverter.GetBytes(-123));
		Assert.Equal(expected.ToArray(), Encode(node));
	}

	[Theory]
	[MemberData(nameof(DisplacementCases))]
	public void ImmediateStoresEncodeEveryBaseAndDisplacement(int addressCode, int displacement)
	{
		var registers = new PhysicalRegisters(false);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(X64.MovStore32, null, registers.Allocate64(Registers[addressCode]),
			Operand.CreateConstant32(displacement), Operand.CreateConstant32(-123));
		var size = displacement == 0 && (addressCode & 7) != 5 ? 0 : displacement is >= -128 and <= 127 ? 1 : 4;
		var sib = (addressCode & 7) == 4;
		var expected = new List<byte>();
		if (addressCode >= 8)
			expected.Add(0x41);
		expected.Add(0xC7);
		expected.Add((byte)((size == 0 ? 0 : size == 1 ? 0x40 : 0x80) | (sib ? 4 : addressCode & 7)));
		if (sib)
			expected.Add((byte)(0x20 | (addressCode & 7)));
		if (size == 1)
			expected.Add(unchecked((byte)displacement));
		else if (size == 4)
			expected.AddRange(BitConverter.GetBytes(displacement));
		expected.AddRange(BitConverter.GetBytes(-123));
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
