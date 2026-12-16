// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.x86;
using Xunit;

namespace Mosa.Compiler.x86.xUnit;

public class X86Bmi2EncodingTests
{
	[Fact]
	public void BitCountInstructionsEncodeTheirMandatoryPrefixes()
	{
		var registers = new PhysicalRegisters(true);
		var destination = registers.Allocate32(CPURegister.EAX);
		var source = registers.Allocate32(CPURegister.EBX);

		Assert.Equal(new byte[] { 0xF3, 0x0F, 0xB8, 0xC3 }, Encode(X86.Popcnt32, destination, source));
		Assert.Equal(new byte[] { 0xF3, 0x0F, 0xBD, 0xC3 }, Encode(X86.Lzcnt32, destination, source));
		Assert.Equal(new byte[] { 0xF3, 0x0F, 0xBC, 0xC3 }, Encode(X86.Tzcnt32, destination, source));
	}

	[Fact]
	public void AndNEncodesDestinationAndSourceOperands()
	{
		var registers = new PhysicalRegisters(true);
		var destination = registers.Allocate32(CPURegister.EAX);
		var left = registers.Allocate32(CPURegister.ECX);
		var right = registers.Allocate32(CPURegister.EBX);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(X86.AndN32, destination, left, right);

		Assert.Equal(new byte[] { 0xC4, 0xE2, 0x70, 0xF2, 0xC3 }, Encode(node));
		Assert.True(node.Instruction.IsZeroFlagModified);
		Assert.True(node.Instruction.IsCarryFlagCleared);
		Assert.True(node.Instruction.IsOverflowFlagCleared);
	}

	[Fact]
	public void BlsrEncodesDestinationInVexAndSourceInModRm()
	{
		var registers = new PhysicalRegisters(true);
		var destination = registers.Allocate32(CPURegister.EAX);
		var source = registers.Allocate32(CPURegister.EBX);

		Assert.Equal(new byte[] { 0xC4, 0xE2, 0x78, 0xF3, 0xCB }, Encode(X86.Blsr32, destination, source));
		Assert.Equal(new byte[] { 0xC4, 0xE2, 0x60, 0xF3, 0xC8 }, Encode(X86.Blsr32, source, destination));
	}

	[Fact]
	public void BlsiAndBextrEncodeDistinctRegisters()
	{
		var registers = new PhysicalRegisters(true);
		var result = registers.Allocate32(CPURegister.EAX);
		var value = registers.Allocate32(CPURegister.EBX);
		var control = registers.Allocate32(CPURegister.ECX);

		Assert.Equal(new byte[] { 0xC4, 0xE2, 0x78, 0xF3, 0xDB }, Encode(X86.Blsi32, result, value));
		Assert.Equal(new byte[] { 0xC4, 0xE2, 0x70, 0xF7, 0xC3 }, Encode(X86.Bextr32, result, value, control));
	}

	[Fact]
	public void ShiftInstructionsEncodeTheirMandatoryPrefixes()
	{
		var registers = new PhysicalRegisters(true);
		var destination = registers.Allocate32(CPURegister.EAX);
		var value = registers.Allocate32(CPURegister.EBX);
		var count = registers.Allocate32(CPURegister.ECX);

		Assert.Equal(new byte[] { 0xC4, 0xE2, 0x72, 0xF7, 0xC3 }, Encode(X86.Sarx32, destination, value, count));
		Assert.Equal(new byte[] { 0xC4, 0xE2, 0x71, 0xF7, 0xC3 }, Encode(X86.Shlx32, destination, value, count));
		Assert.Equal(new byte[] { 0xC4, 0xE2, 0x73, 0xF7, 0xC3 }, Encode(X86.Shrx32, destination, value, count));
	}

	[Fact]
	public void RdSeed32EncodesTheRegisterDestination()
	{
		var registers = new PhysicalRegisters(true);
		var destination = registers.Allocate32(CPURegister.EAX);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(X86.RdSeed32, destination);

		Assert.Equal(new byte[] { 0xF3, 0x0F, 0xC7, 0xF8 }, Encode(node));
	}

	private static byte[] Encode(BaseInstruction instruction, Operand result, Operand operand1)
	{
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(instruction, result, operand1);
		return Encode(node);
	}

	private static byte[] Encode(BaseInstruction instruction, Operand result, Operand operand1, Operand operand2)
	{
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(instruction, result, operand1, operand2);
		return Encode(node);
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
