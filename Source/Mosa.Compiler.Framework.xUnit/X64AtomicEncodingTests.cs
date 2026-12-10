// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.x64;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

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
