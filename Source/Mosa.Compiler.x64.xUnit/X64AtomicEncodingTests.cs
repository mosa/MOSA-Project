// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.x64;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64AtomicEncodingTests
{
	[Theory]
	[InlineData(0, 0x44, 0x4C, new byte[] { 0x0B })]
	[InlineData(1, 0x44, 0x4C, new byte[] { 0x4D, 0x00 })]
	[InlineData(2, 0x44, 0x4C, new byte[] { 0x0C, 0x24 })]
	[InlineData(3, 0x45, 0x4D, new byte[] { 0x0C, 0x24 })]
	[InlineData(4, 0x45, 0x4D, new byte[] { 0x4D, 0x00 })]
	[InlineData(5, 0x45, 0x4D, new byte[] { 0x0A })]
	public void AtomicMemoryInstructionsEncodeExtendedRegistersAndSpecialBases(int baseRegister, byte rex32, byte rex64, byte[] addressBytes)
	{
		var registers = new PhysicalRegisters(false);
		var address = registers.Allocate64(baseRegister switch
		{
			0 => CPURegister.RBX,
			1 => CPURegister.RBP,
			2 => CPURegister.RSP,
			3 => CPURegister.R12,
			4 => CPURegister.R13,
			_ => CPURegister.R10
		});
		var value32 = registers.Allocate32(CPURegister.R9);
		var value64 = registers.Allocate64(CPURegister.R9);
		var eax = registers.Allocate32(CPURegister.RAX);
		var rax = registers.Allocate64(CPURegister.RAX);

		CheckCompareExchange(X64.CmpXChgLoad32, eax, address, value32, [0xF0, rex32, 0x0F, 0xB1, .. addressBytes]);
		CheckCompareExchange(X64.CmpXChgLoad64, rax, address, value64, [0xF0, rex64, 0x0F, 0xB1, .. addressBytes]);
		CheckExchange(X64.XAddLoad32, address, value32, [0xF0, rex32, 0x0F, 0xC1, .. addressBytes]);
		CheckExchange(X64.XAddLoad64, address, value64, [0xF0, rex64, 0x0F, 0xC1, .. addressBytes]);
		CheckExchange(X64.XChgLoad32, address, value32, [rex32, 0x87, .. addressBytes]);
		CheckExchange(X64.XChgLoad64, address, value64, [rex64, 0x87, .. addressBytes]);
	}

	[Fact]
	public void Atomic32BitInstructionsSuppressUnnecessaryRexPrefix()
	{
		var registers = new PhysicalRegisters(false);
		var address = registers.Allocate64(CPURegister.RBX);
		var value = registers.Allocate32(CPURegister.RCX);
		var accumulator = registers.Allocate32(CPURegister.RAX);
		CheckCompareExchange(X64.CmpXChgLoad32, accumulator, address, value, [0xF0, 0x0F, 0xB1, 0x0B]);
		CheckExchange(X64.XAddLoad32, address, value, [0xF0, 0x0F, 0xC1, 0x0B]);
		CheckExchange(X64.XChgLoad32, address, value, [0x87, 0x0B]);
	}

	[Theory]
	[InlineData(false, 127, 0x44, new byte[] { 0x4C, 0x24, 0x7F })]
	[InlineData(false, 128, 0x44, new byte[] { 0x8C, 0x24, 0x80, 0x00, 0x00, 0x00 })]
	[InlineData(true, -128, 0x45, new byte[] { 0x4C, 0x24, 0x80 })]
	[InlineData(true, -129, 0x45, new byte[] { 0x8C, 0x24, 0x7F, 0xFF, 0xFF, 0xFF })]
	public void ExchangeEncodesStackLikeBaseDisplacements(bool extended, int displacement, byte rex, byte[] addressBytes)
	{
		var registers = new PhysicalRegisters(false);
		var address = registers.Allocate64(extended ? CPURegister.R12 : CPURegister.RSP);
		var offset = Operand.CreateConstant32(displacement);
		CheckExchangeAddressForms(registers, address, offset, rex, addressBytes);
	}

	[Theory]
	[InlineData(0, 0x47, new byte[] { 0x0C, 0x1A })]
	[InlineData(1, 0x47, new byte[] { 0x4C, 0x25, 0x00 })]
	[InlineData(2, 0x46, new byte[] { 0x0C, 0x24 })]
	[InlineData(3, 0x46, new byte[] { 0x0C, 0x24 })]
	[InlineData(4, 0x44, new byte[] { 0x4C, 0x1D, 0x00 })]
	public void ExchangeEncodesRegisterIndexes(int testCase, byte rex, byte[] addressBytes)
	{
		var registers = new PhysicalRegisters(false);
		var address = registers.Allocate64(testCase switch
		{
			0 => CPURegister.R10,
			1 => CPURegister.R13,
			2 => CPURegister.RSP,
			3 => CPURegister.R12,
			_ => CPURegister.RBP
		});
		var index = registers.Allocate64(testCase switch
		{
			0 => CPURegister.R11,
			1 or 2 => CPURegister.R12,
			3 => CPURegister.RSP,
			_ => CPURegister.RBX
		});
		CheckExchangeAddressForms(registers, address, index, rex, addressBytes);
	}

	[Fact]
	public void ExchangeRejectsTwoStackPointerRegisters()
	{
		var registers = new PhysicalRegisters(false);
		var address = registers.Allocate64(CPURegister.RSP);
		var value = registers.Allocate64(CPURegister.R9);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		foreach (var instruction in new[] { X64.XAddLoad32, X64.XAddLoad64, X64.XChgLoad32, X64.XChgLoad64 })
		{
			node.SetInstruction(instruction, value, address, address, value);
			Assert.Throws<Mosa.Compiler.Common.Exceptions.CompilerException>(() => Check(node, []));
		}
	}

	private static void CheckExchangeAddressForms(PhysicalRegisters registers, Operand address, Operand offset, byte rex, byte[] addressBytes)
	{
		var value32 = registers.Allocate32(CPURegister.R9);
		var value64 = registers.Allocate64(CPURegister.R9);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(X64.XAddLoad32, value32, address, offset, value32);
		Check(node, [0xF0, rex, 0x0F, 0xC1, .. addressBytes]);
		node.SetInstruction(X64.XAddLoad64, value64, address, offset, value64);
		Check(node, [0xF0, (byte)(rex | 8), 0x0F, 0xC1, .. addressBytes]);
		node.SetInstruction(X64.XChgLoad32, value32, address, offset, value32);
		Check(node, [rex, 0x87, .. addressBytes]);
		node.SetInstruction(X64.XChgLoad64, value64, address, offset, value64);
		Check(node, [(byte)(rex | 8), 0x87, .. addressBytes]);
	}

	private static void CheckCompareExchange(BaseInstruction instruction, Operand accumulator, Operand address, Operand value, byte[] expected)
	{
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(instruction, accumulator, accumulator, address, Operand.Constant32_0, value);
		Check(node, expected);
	}

	private static void CheckExchange(BaseInstruction instruction, Operand address, Operand value, byte[] expected)
	{
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(instruction, value, address, Operand.Constant32_0, value);
		Check(node, expected);
	}

	private static void Check(Node node, byte[] expected)
	{
		using var stream = new MemoryStream();
		var encoder = new OpcodeEncoder(8);
		var linker = (MosaLinker)RuntimeHelpers.GetUninitializedObject(typeof(MosaLinker));
		_ = new CodeEmitter("test", linker, stream, encoder);
		node.Instruction.Emit(node, encoder);
		Assert.Equal(expected, stream.ToArray());
		Assert.True(node.Instruction.IsMemoryRead);
		Assert.True(node.Instruction.IsMemoryWrite);
		Assert.True(node.Instruction.HasUnspecifiedSideEffect);
	}
}
