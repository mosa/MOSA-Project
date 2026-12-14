// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Xunit;

namespace Mosa.Compiler.x86.xUnit;

public class InvlpgEncodingTests
{
	[Theory]
	[InlineData(0, 0x20)]
	[InlineData(4, 0x24)]
	[InlineData(5, 0x25)]
	[InlineData(7, 0x27)]
	public void X86RegisterAddressUsesInvlpgWithValidSib(int index, byte sib)
	{
		var register = new Architecture().RegisterSet[index];
		var operand = new PhysicalRegisters(true).Allocate32(register);
		Assert.Equal(new byte[] { 0x0F, 0x01, 0x7C, sib, 0x00 }, Emit(X86.Invlpg, operand));
	}

	[Fact]
	public void X86ConstantAddressUsesAbsoluteDisp32()
	{
		Assert.Equal(new byte[] { 0x0F, 0x01, 0x3D, 0x00, 0x10, 0x00, 0x00 },
			Emit(X86.Invlpg, Operand.CreateConstant32(0x1000)));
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
