// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Xunit;

namespace Mosa.Compiler.x86.xUnit;

public class ExtendedStateEncodingTests
{
	[Theory]
	[InlineData(0, 0x20)]
	[InlineData(4, 0x24)]
	[InlineData(5, 0x25)]
	[InlineData(7, 0x27)]
	public void RegisterAddressEncodesMemoryOperand(int index, byte sib)
	{
		var register = new Architecture().RegisterSet[index];
		var operand = new PhysicalRegisters(true).Allocate32(register);
		Assert.Equal(new byte[] { 0x0F, 0xAE, 0x44, sib, 0x00 }, Emit(X86.Fxsave, operand));
		Assert.Equal(new byte[] { 0x0F, 0xAE, 0x4C, sib, 0x00 }, Emit(X86.Fxrstor, operand));
	}

	[Fact]
	public void ConstantAddressEncodesAbsoluteMemoryOperand()
	{
		var address = Operand.CreateConstant32(0x1000);
		Assert.Equal(new byte[] { 0x0F, 0xAE, 0x05, 0x00, 0x10, 0x00, 0x00 }, Emit(X86.Fxsave, address));
		Assert.Equal(new byte[] { 0x0F, 0xAE, 0x0D, 0x00, 0x10, 0x00, 0x00 }, Emit(X86.Fxrstor, address));
	}

	[Theory]
	[InlineData(0, 0x20)]
	[InlineData(4, 0x24)]
	[InlineData(5, 0x25)]
	[InlineData(7, 0x27)]
	public void XsaveAndXrstorEncodeRegisterAddress(int index, byte sib)
	{
		var registers = new PhysicalRegisters(true);
		var address = registers.Allocate32(new Architecture().RegisterSet[index]);
		var eax = registers.Allocate32(CPURegister.EAX);
		var edx = registers.Allocate32(CPURegister.EDX);

		Assert.Equal(new byte[] { 0x0F, 0xAE, 0x64, sib, 0x00 }, Emit(X86.Xsave, address, eax, edx));
		Assert.Equal(new byte[] { 0x0F, 0xAE, 0x6C, sib, 0x00 }, Emit(X86.Xrstor, address, eax, edx));
		Assert.True(X86.Xsave.IsMemoryRead);
		Assert.True(X86.Xsave.IsMemoryWrite);
		Assert.True(X86.Xrstor.IsMemoryRead);
	}

	[Fact]
	public void XsaveFamilyEncodesAbsoluteAddressAndRequiresMaskRegisters()
	{
		var registers = new PhysicalRegisters(true);
		var address = Operand.CreateConstant32(0x1000);
		var eax = registers.Allocate32(CPURegister.EAX);
		var ecx = registers.Allocate32(CPURegister.ECX);
		var edx = registers.Allocate32(CPURegister.EDX);

		Assert.Equal(new byte[] { 0x0F, 0xAE, 0x25, 0x00, 0x10, 0x00, 0x00 }, Emit(X86.Xsave, address, eax, edx));
		Assert.Equal(new byte[] { 0x0F, 0xAE, 0x2D, 0x00, 0x10, 0x00, 0x00 }, Emit(X86.Xrstor, address, eax, edx));
		Assert.Equal(new byte[] { 0x0F, 0x01, 0xD1 }, Emit(X86.Xsetbv, ecx, eax, edx));
		Assert.Throws<CompilerException>(() => Emit(X86.Xsave, address, ecx, edx));
		Assert.Throws<CompilerException>(() => Emit(X86.Xrstor, address, eax, ecx));
		Assert.Throws<CompilerException>(() => Emit(X86.Xsetbv, eax, ecx, edx));
	}

	[Fact]
	public void XgetbvEncodesAndRequiresEcx()
	{
		var registers = new PhysicalRegisters(true);
		var eax = registers.Allocate32(CPURegister.EAX);
		var ecx = registers.Allocate32(CPURegister.ECX);
		var edx = registers.Allocate32(CPURegister.EDX);
		var node = new BasicBlocks().CreateBlock().AfterFirst;

		node.SetInstruction2(X86.Xgetbv, eax, edx, ecx);
		Assert.Equal(new byte[] { 0x0F, 0x01, 0xD0 }, Emit(X86.Xgetbv, node));

		node.SetInstruction2(X86.Xgetbv, eax, edx, eax);
		Assert.Throws<CompilerException>(() => Emit(X86.Xgetbv, node));

		node.SetInstruction2(X86.Xgetbv, ecx, edx, ecx);
		Assert.Throws<CompilerException>(() => Emit(X86.Xgetbv, node));

		node.SetInstruction2(X86.Xgetbv, eax, ecx, ecx);
		Assert.Throws<CompilerException>(() => Emit(X86.Xgetbv, node));
	}

	private static byte[] Emit(BaseInstruction instruction, Operand operand1, Operand operand2, Operand operand3)
	{
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(instruction, null, operand1, operand2, operand3);
		return Emit(instruction, node);
	}

	private static byte[] Emit(BaseInstruction instruction, Operand operand)
	{
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(instruction, null, operand);
		return Emit(instruction, node);
	}

	private static byte[] Emit(BaseInstruction instruction, Node node)
	{
		using var stream = new MemoryStream();
		var encoder = new OpcodeEncoder(8);
		var linker = (MosaLinker)RuntimeHelpers.GetUninitializedObject(typeof(MosaLinker));
		_ = new CodeEmitter("test", linker, stream, encoder);
		instruction.Emit(node, encoder);
		return stream.ToArray();
	}
}
