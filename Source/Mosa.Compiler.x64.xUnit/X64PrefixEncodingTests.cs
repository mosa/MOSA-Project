// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64PrefixEncodingTests
{
	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void ScalarFloatingPointMovesAndArithmeticPlaceRexAfterMandatoryPrefix(bool isDouble, bool extended)
	{
		var registers = new PhysicalRegisters(false);
		var value = isDouble ? registers.AllocateR8(extended ? CPURegister.XMM9 : CPURegister.XMM1) : registers.AllocateR4(extended ? CPURegister.XMM9 : CPURegister.XMM1);
		var source = isDouble ? registers.AllocateR8(extended ? CPURegister.XMM10 : CPURegister.XMM2) : registers.AllocateR4(extended ? CPURegister.XMM10 : CPURegister.XMM2);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		var prefix = isDouble ? (byte)0xF2 : (byte)0xF3;
		var rex = isDouble ? (extended ? (byte)0x4D : (byte)0x48) : (byte)0x45;

		node.SetInstruction(isDouble ? X64.Movsd : X64.Movss, value, source);
		var expected = new List<byte> { prefix };
		if (isDouble || extended) expected.Add(rex);
		expected.AddRange([0x0F, 0x10, 0xCA]);
		Assert.Equal(expected, Encode(node));

		node.SetInstruction(isDouble ? X64.Addsd : X64.Addss, value, value, source);
		expected.Clear();
		expected.Add(prefix);
		if (extended) expected.Add(0x45);
		expected.AddRange([0x0F, 0x58, 0xCA]);
		Assert.Equal(expected, Encode(node));
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void ScalarFloatingPointLoadsAndStoresPlaceRexBeforeOpcodeEscape(bool isDouble, bool extended)
	{
		var registers = new PhysicalRegisters(false);
		var value = isDouble ? registers.AllocateR8(extended ? CPURegister.XMM8 : CPURegister.XMM0) : registers.AllocateR4(extended ? CPURegister.XMM8 : CPURegister.XMM0);
		var address = registers.Allocate64(CPURegister.RSP);
		var offset = Operand.CreateConstant32(64);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		var prefix = isDouble ? (byte)0xF2 : (byte)0xF3;

		node.SetInstruction(isDouble ? X64.MovsdStore : X64.MovssStore, null, address, offset, value);
		var expected = new List<byte> { prefix };
		if (extended) expected.Add(0x44);
		expected.AddRange([0x0F, 0x11, 0x44, 0x24, 0x40]);
		Assert.Equal(expected, Encode(node));

		node.SetInstruction(isDouble ? X64.MovsdLoad : X64.MovssLoad, value, address, offset);
		expected[extended ? 3 : 2] = 0x10;
		Assert.Equal(expected, Encode(node));
	}

	[Fact]
	public void UnprefixedSseStoreAndConditionalMovePlaceRexBeforeOpcodeEscape()
	{
		var registers = new PhysicalRegisters(false);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		var address = registers.Allocate64(CPURegister.RSP);
		var value = registers.AllocateR4(CPURegister.XMM8);
		node.SetInstruction(X64.MovupsStore, null, address, Operand.CreateConstant32(64), value);
		Assert.Equal(new byte[] { 0x44, 0x0F, 0x11, 0x44, 0x24, 0x40 }, Encode(node));

		var result = registers.Allocate64(CPURegister.R10);
		var source = registers.Allocate64(CPURegister.R9);
		node.SetInstruction(X64.CMov64, ConditionCode.Equal, result, result, source);
		Assert.Equal(new byte[] { 0x4D, 0x0F, 0x44, 0xD1 }, Encode(node));
	}

	[Fact]
	public void ScalarConversionsAndSquareRootsEncodePrefixAndIndependentRegisterExtensions()
	{
		var cases = new (BaseInstruction Instruction, byte Prefix, byte Opcode, bool Wide, int Kind)[]
		{
			(X64.Cvtsd2ss, 0xF2, 0x5A, false, 0),
			(X64.Cvtss2sd, 0xF3, 0x5A, false, 0),
			(X64.Sqrtss, 0xF3, 0x51, false, 0),
			(X64.Sqrtsd, 0xF2, 0x51, false, 0),
			(X64.Cvtsi2sd32, 0xF2, 0x2A, false, 1),
			(X64.Cvtsi2sd64, 0xF2, 0x2A, true, 1),
			(X64.Cvtsi2ss32, 0xF3, 0x2A, false, 1),
			(X64.Cvtsi2ss64, 0xF3, 0x2A, true, 1),
			(X64.Cvttsd2si32, 0xF2, 0x2C, false, 2),
			(X64.Cvttsd2si64, 0xF2, 0x2C, true, 2),
			(X64.Cvttss2si32, 0xF3, 0x2C, false, 2),
			(X64.Cvttss2si64, 0xF3, 0x2C, true, 2)
		};

		foreach (var (instruction, prefix, opcode, wide, kind) in cases)
		{
			foreach (var extendedResult in new[] { false, true })
			{
				foreach (var extendedSource in new[] { false, true })
				{
					var registers = new PhysicalRegisters(false);
					var result = kind == 2 ? registers.Allocate64(extendedResult ? CPURegister.R9 : CPURegister.RCX) : registers.AllocateR8(extendedResult ? CPURegister.XMM9 : CPURegister.XMM1);
					var source = kind == 1 ? registers.Allocate64(extendedSource ? CPURegister.R10 : CPURegister.RDX) : registers.AllocateR8(extendedSource ? CPURegister.XMM10 : CPURegister.XMM2);
					var node = new BasicBlocks().CreateBlock().AfterFirst;
					node.SetInstruction(instruction, result, source);
					var expected = new List<byte> { prefix };
					var rex = (byte)(0x40 | (wide ? 8 : 0) | (extendedResult ? 4 : 0) | (extendedSource ? 1 : 0));
					if (rex != 0x40) expected.Add(rex);
					expected.AddRange([0x0F, opcode, 0xCA]);
					Assert.Equal(expected, Encode(node));
				}
			}
		}
	}

	[Fact]
	public void ScalarArithmeticEncodesPrefixesForExtendedRegisters()
	{
		var cases = new (BaseInstruction Instruction, byte Prefix, byte Opcode)[]
		{
			(X64.Addsd, 0xF2, 0x58), (X64.Addss, 0xF3, 0x58),
			(X64.Subsd, 0xF2, 0x5C), (X64.Subss, 0xF3, 0x5C),
			(X64.Mulsd, 0xF2, 0x59), (X64.Mulss, 0xF3, 0x59),
			(X64.Divsd, 0xF2, 0x5E), (X64.Divss, 0xF3, 0x5E)
		};
		var registers = new PhysicalRegisters(false);
		var result = registers.AllocateR8(CPURegister.XMM9);
		var source = registers.AllocateR8(CPURegister.XMM10);
		var node = new BasicBlocks().CreateBlock().AfterFirst;

		foreach (var (instruction, prefix, opcode) in cases)
		{
			node.SetInstruction(instruction, result, result, source);
			Assert.Equal(new byte[] { prefix, 0x45, 0x0F, opcode, 0xCA }, Encode(node));
		}
	}

	[Fact]
	public void OperandSizePrefixesAndThreeByteOpcodesPrecedeExtendedRegisters()
	{
		var registers = new PhysicalRegisters(false);
		var result = registers.AllocateR8(CPURegister.XMM9);
		var source = registers.AllocateR8(CPURegister.XMM10);
		var integer = registers.Allocate64(CPURegister.R9);
		var node = new BasicBlocks().CreateBlock().AfterFirst;

		node.SetInstruction(X64.PXor, result, source);
		Assert.Equal(new byte[] { 0x66, 0x45, 0x0F, 0xEF, 0xCA }, Encode(node));
		node.SetInstruction(X64.Ucomisd, null, result, source);
		Assert.Equal(new byte[] { 0x66, 0x45, 0x0F, 0x2E, 0xCA }, Encode(node));
		node.SetInstruction(X64.Comisd, null, result, source);
		Assert.Equal(new byte[] { 0x66, 0x45, 0x0F, 0x2F, 0xCA }, Encode(node));
		node.SetInstruction(X64.Movdi64sd, integer, source);
		Assert.Equal(new byte[] { 0x66, 0x4D, 0x0F, 0x7E, 0xD1 }, Encode(node));
		node.SetInstruction(X64.Movdsdi64, source, integer);
		Assert.Equal(new byte[] { 0x66, 0x4D, 0x0F, 0x6E, 0xD1 }, Encode(node));
		node.SetInstruction(X64.Pextrd32, registers.Allocate32(CPURegister.R9), source, Operand.CreateConstant32(1));
		Assert.Equal(new byte[] { 0x66, 0x45, 0x0F, 0x3A, 0x16, 0xD1, 0x01 }, Encode(node));
		node.SetInstruction(X64.Pextrd64, integer, source, Operand.CreateConstant32(1));
		Assert.Equal(new byte[] { 0x66, 0x4D, 0x0F, 0x3A, 0x16, 0xD1, 0x01 }, Encode(node));
		node.SetInstruction(X64.Roundsd, result, result, Operand.CreateConstant32(3));
		Assert.Equal(new byte[] { 0x66, 0x45, 0x0F, 0x3A, 0x0B, 0xC9, 0x03 }, Encode(node));
		node.SetInstruction(X64.Roundss, result, result, Operand.CreateConstant32(3));
		Assert.Equal(new byte[] { 0x66, 0x45, 0x0F, 0x3A, 0x0A, 0xC9, 0x03 }, Encode(node));
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void MoveIntegerToXmmExtendsDestinationAndSourceIndependently(bool extendedResult, bool extendedSource)
	{
		var registers = new PhysicalRegisters(false);
		var result = registers.AllocateR8(extendedResult ? CPURegister.XMM10 : CPURegister.XMM2);
		var source = registers.Allocate64(extendedSource ? CPURegister.R9 : CPURegister.RCX);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(X64.Movdsdi64, result, source);
		var rex = (byte)(0x48 | (extendedResult ? 4 : 0) | (extendedSource ? 1 : 0));
		Assert.Equal(new byte[] { 0x66, rex, 0x0F, 0x6E, 0xD1 }, Encode(node));
	}

	[Fact]
	public void FloatingPointMemoryOperandsExtendBaseAndDataRegistersIndependently()
	{
		var registers = new PhysicalRegisters(false);
		var value = registers.AllocateR8(CPURegister.XMM9);
		var address = registers.Allocate64(CPURegister.R10);
		var offset = Operand.CreateConstant32(64);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		foreach (var (load, store, prefix) in new[]
		{
			(X64.MovsdLoad, X64.MovsdStore, (byte)0xF2),
			(X64.MovssLoad, X64.MovssStore, (byte)0xF3)
		})
		{
			node.SetInstruction(load, value, address, offset);
			Assert.Equal(new byte[] { prefix, 0x45, 0x0F, 0x10, 0x4A, 0x40 }, Encode(node));
			node.SetInstruction(store, null, address, offset, value);
			Assert.Equal(new byte[] { prefix, 0x45, 0x0F, 0x11, 0x4A, 0x40 }, Encode(node));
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
