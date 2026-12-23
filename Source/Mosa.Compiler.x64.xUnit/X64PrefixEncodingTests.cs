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
