// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.x86;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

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
