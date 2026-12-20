// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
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

	private static byte[] Emit(BaseInstruction instruction, Operand operand)
	{
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(instruction, null, operand);
		using var stream = new MemoryStream();
		var encoder = new OpcodeEncoder(8);
		var linker = (MosaLinker)RuntimeHelpers.GetUninitializedObject(typeof(MosaLinker));
		_ = new CodeEmitter("test", linker, stream, encoder);
		instruction.Emit(node, encoder);
		return stream.ToArray();
	}
}
