// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.x86;
using Xunit;

namespace Mosa.Compiler.x86.xUnit;

public class X86AtomicEncodingTests
{
	[Theory]
	[InlineData(0, new byte[] { 0xF0, 0x0F, 0xB1, 0x0B })]
	[InlineData(1, new byte[] { 0xF0, 0x0F, 0xB1, 0x4D, 0x00 })]
	[InlineData(2, new byte[] { 0xF0, 0x0F, 0xB1, 0x0C, 0x24 })]
	public void CompareExchangeIncludesLockAndCorrectAddress(int addressRegister, byte[] expected)
	{
		var registers = new PhysicalRegisters(true);
		var accumulator = registers.Allocate32(CPURegister.EAX);
		var value = registers.Allocate32(CPURegister.ECX);
		var address = registers.Allocate32(addressRegister == 0 ? CPURegister.EBX : addressRegister == 1 ? CPURegister.EBP : CPURegister.ESP);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(X86.CmpXChgLoad32, accumulator, accumulator, address, Operand.Constant32_0, value);

		Assert.Equal(expected, Emit(node));
		Assert.True(node.Instruction.IsMemoryWrite);
		Assert.True(node.Instruction.HasUnspecifiedSideEffect);
	}

	[Fact]
	public void ExchangeAddIncludesLockInInstruction()
	{
		var registers = new PhysicalRegisters(true);
		var address = registers.Allocate32(CPURegister.EBX);
		var value = registers.Allocate32(CPURegister.ECX);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(X86.XAddLoad32, value, address, Operand.Constant32_0, value);

		Assert.Equal(new byte[] { 0xF0, 0x0F, 0xC1, 0x0B }, Emit(node));
		Assert.True(node.Instruction.IsMemoryWrite);
		Assert.True(node.Instruction.HasUnspecifiedSideEffect);
	}

	[Fact]
	public void ExchangeWithMemoryIsImplicitlyLocked()
	{
		var registers = new PhysicalRegisters(true);
		var address = registers.Allocate32(CPURegister.EBX);
		var value = registers.Allocate32(CPURegister.ECX);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(X86.XChgLoad32, value, address, Operand.Constant32_0, value);

		Assert.Equal(new byte[] { 0x87, 0x0B }, Emit(node));
		Assert.True(node.Instruction.IsMemoryWrite);
		Assert.True(node.Instruction.HasUnspecifiedSideEffect);
	}

	[Theory]
	[InlineData(0, new byte[] { 0xF0, 0x0F, 0xC7, 0x0E })]
	[InlineData(1, new byte[] { 0xF0, 0x0F, 0xC7, 0x4D, 0x00 })]
	[InlineData(2, new byte[] { 0xF0, 0x0F, 0xC7, 0x0C, 0x24 })]
	public void CompareExchange64IncludesLockAndCorrectAddress(int addressRegister, byte[] expected)
	{
		var registers = new PhysicalRegisters(true);
		var eax = registers.Allocate32(CPURegister.EAX);
		var edx = registers.Allocate32(CPURegister.EDX);
		var ebx = registers.Allocate32(CPURegister.EBX);
		var ecx = registers.Allocate32(CPURegister.ECX);
		var address = registers.Allocate32(addressRegister == 0 ? CPURegister.ESI : addressRegister == 1 ? CPURegister.EBP : CPURegister.ESP);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction2(X86.CmpXChgLoad64, eax, edx, address, eax, edx);
		node.AppendOperands([ebx, ecx]);

		Assert.Equal(expected, Emit(node));
		Assert.True(node.Instruction.IsMemoryRead);
		Assert.True(node.Instruction.IsMemoryWrite);
		Assert.True(node.Instruction.HasUnspecifiedSideEffect);
		Assert.True(node.Instruction.IsZeroFlagModified);
	}

	[Theory]
	[InlineData(127, new byte[] { 0xF0, 0x0F, 0xC1, 0x4C, 0x24, 0x7F }, new byte[] { 0x87, 0x4C, 0x24, 0x7F })]
	[InlineData(128, new byte[] { 0xF0, 0x0F, 0xC1, 0x8C, 0x24, 0x80, 0x00, 0x00, 0x00 }, new byte[] { 0x87, 0x8C, 0x24, 0x80, 0x00, 0x00, 0x00 })]
	[InlineData(-129, new byte[] { 0xF0, 0x0F, 0xC1, 0x8C, 0x24, 0x7F, 0xFF, 0xFF, 0xFF }, new byte[] { 0x87, 0x8C, 0x24, 0x7F, 0xFF, 0xFF, 0xFF })]
	public void ExchangeInstructionsEncodeEspDisplacements(int displacement, byte[] add, byte[] exchange)
	{
		var registers = new PhysicalRegisters(true);
		var address = registers.Allocate32(CPURegister.ESP);
		var value = registers.Allocate32(CPURegister.ECX);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(X86.XAddLoad32, value, address, Operand.CreateConstant32(displacement), value);
		Assert.Equal(add, Emit(node));
		node.SetInstruction(X86.XChgLoad32, value, address, Operand.CreateConstant32(displacement), value);
		Assert.Equal(exchange, Emit(node));
	}

	private static byte[] Emit(Node node)
	{
		using var stream = new MemoryStream();
		var encoder = new OpcodeEncoder(8);
		var linker = (MosaLinker)RuntimeHelpers.GetUninitializedObject(typeof(MosaLinker));
		_ = new CodeEmitter("test", linker, stream, encoder);
		node.Instruction.Emit(node, encoder);
		return stream.ToArray();
	}
}
