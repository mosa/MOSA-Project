// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class ExtendedStateEncodingTests
{
	[Theory]
	[InlineData(0, 0x20, 0x48)]
	[InlineData(4, 0x24, 0x48)]
	[InlineData(5, 0x25, 0x48)]
	[InlineData(7, 0x27, 0x48)]
	[InlineData(8, 0x20, 0x49)]
	[InlineData(12, 0x24, 0x49)]
	[InlineData(13, 0x25, 0x49)]
	[InlineData(15, 0x27, 0x49)]
	public void RegisterAddressEncodes64BitFormatAndValidSib(int index, byte sib, byte rex)
	{
		var register = new Architecture().RegisterSet[index];
		var operand = new PhysicalRegisters(false).Allocate64(register);
		Assert.Equal(new byte[] { rex, 0x0F, 0xAE, 0x44, sib, 0x00 }, Emit(X64.Fxsave, operand));
		Assert.Equal(new byte[] { rex, 0x0F, 0xAE, 0x4C, sib, 0x00 }, Emit(X64.Fxrstor, operand));
		Assert.True(X64.Fxsave.HasUnspecifiedSideEffect);
		Assert.True(X64.Fxrstor.HasUnspecifiedSideEffect);
	}

	[Fact]
	public void InstructionsRejectDirectConstantAddresses()
	{
		var address = Operand.CreateConstant64(0x1234567887654321UL);
		Assert.Throws<CompilerException>(() => Emit(X64.Fxsave, address));
		Assert.Throws<CompilerException>(() => Emit(X64.Fxrstor, address));
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void IntrinsicsMaterializeFullWidthAddressBeforeInstruction(bool restore, bool constant)
	{
		var registers = new VirtualRegisters(false);
		var address = constant ? Operand.CreateConstant64(0x1234567887654321UL) : registers.Allocate64();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(IR.Move64, registers.Allocate64(), address);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.PhysicalRegisters)).SetValue(transform, new PhysicalRegisters(false));
		var handler = typeof(X64).Assembly.GetType("Mosa.Compiler.x64.Intrinsic.IntrinsicMethods")
			.GetMethod(restore ? "Fxrstor" : "Fxsave", BindingFlags.NonPublic | BindingFlags.Static);

		handler.Invoke(null, [context, transform]);

		Assert.Same(restore ? X64.Fxrstor : X64.Fxsave, context.Instruction);
		Assert.True(context.Operand1.IsPhysicalRegister);
		Assert.True(context.Operand1.IsInt64);
		Assert.Same(X64.Mov64, context.Node.Previous.Instruction);
		Assert.Same(context.Node.Previous.Result, context.Operand1);
		Assert.Same(address, context.Node.Previous.Operand1);
		if (restore)
			Assert.Same(IR.KillAll, context.Node.Previous.Previous.Instruction);
	}

	[Theory]
	[InlineData(0, 0x20, 0x48)]
	[InlineData(4, 0x24, 0x48)]
	[InlineData(5, 0x25, 0x48)]
	[InlineData(7, 0x27, 0x48)]
	[InlineData(8, 0x20, 0x49)]
	[InlineData(12, 0x24, 0x49)]
	[InlineData(13, 0x25, 0x49)]
	[InlineData(15, 0x27, 0x49)]
	public void XsaveAndXrstorEncode64BitFormat(int index, byte sib, byte rex)
	{
		var registers = new PhysicalRegisters(false);
		var address = registers.Allocate64(new Architecture().RegisterSet[index]);
		var eax = registers.Allocate32(CPURegister.RAX);
		var edx = registers.Allocate32(CPURegister.RDX);

		Assert.Equal(new byte[] { rex, 0x0F, 0xAE, 0x64, sib, 0x00 }, Emit(X64.Xsave, address, eax, edx));
		Assert.Equal(new byte[] { rex, 0x0F, 0xAE, 0x6C, sib, 0x00 }, Emit(X64.Xrstor, address, eax, edx));
		Assert.True(X64.Xsave.IsMemoryRead);
		Assert.True(X64.Xsave.IsMemoryWrite);
		Assert.True(X64.Xrstor.IsMemoryRead);
	}

	[Fact]
	public void XsaveFamilyRequiresMaskRegistersAndRegisterAddress()
	{
		var registers = new PhysicalRegisters(false);
		var address = registers.Allocate64(CPURegister.RBX);
		var eax = registers.Allocate32(CPURegister.RAX);
		var ecx = registers.Allocate32(CPURegister.RCX);
		var edx = registers.Allocate32(CPURegister.RDX);

		Assert.Equal(new byte[] { 0x0F, 0x01, 0xD1 }, Emit(X64.Xsetbv, ecx, eax, edx));
		Assert.Throws<CompilerException>(() => Emit(X64.Xsave, address, ecx, edx));
		Assert.Throws<CompilerException>(() => Emit(X64.Xrstor, address, eax, ecx));
		Assert.Throws<CompilerException>(() => Emit(X64.Xsetbv, eax, ecx, edx));
		Assert.Throws<CompilerException>(() => Emit(X64.Xsave, Operand.CreateConstant64(0x1000), eax, edx));
	}

	[Fact]
	public void XgetbvEncodesAndRequiresEcx()
	{
		var registers = new PhysicalRegisters(false);
		var eax = registers.Allocate32(CPURegister.RAX);
		var ecx = registers.Allocate32(CPURegister.RCX);
		var edx = registers.Allocate32(CPURegister.RDX);
		var node = new BasicBlocks().CreateBlock().AfterFirst;

		node.SetInstruction2(X64.Xgetbv, eax, edx, ecx);
		Assert.Equal(new byte[] { 0x0F, 0x01, 0xD0 }, Emit(X64.Xgetbv, node));

		node.SetInstruction2(X64.Xgetbv, eax, edx, eax);
		Assert.Throws<CompilerException>(() => Emit(X64.Xgetbv, node));

		node.SetInstruction2(X64.Xgetbv, ecx, edx, ecx);
		Assert.Throws<CompilerException>(() => Emit(X64.Xgetbv, node));

		node.SetInstruction2(X64.Xgetbv, eax, ecx, ecx);
		Assert.Throws<CompilerException>(() => Emit(X64.Xgetbv, node));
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
