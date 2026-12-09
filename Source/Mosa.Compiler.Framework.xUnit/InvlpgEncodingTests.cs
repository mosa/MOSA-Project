// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework.Linker;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class InvlpgEncodingTests
{
	[Theory]
	[InlineData(0, 0x20)]
	[InlineData(4, 0x24)]
	[InlineData(5, 0x25)]
	[InlineData(7, 0x27)]
	public void X86RegisterAddressUsesInvlpgWithValidSib(int index, byte sib)
	{
		var register = new Mosa.Compiler.x86.Architecture().RegisterSet[index];
		var operand = new PhysicalRegisters(true).Allocate32(register);

		Assert.Equal(new byte[] { 0x0F, 0x01, 0x7C, sib, 0x00 }, Emit(Mosa.Compiler.x86.X86.Invlpg, operand));
	}

	[Fact]
	public void X86ConstantAddressUsesAbsoluteDisp32()
	{
		Assert.Equal(new byte[] { 0x0F, 0x01, 0x3D, 0x00, 0x10, 0x00, 0x00 },
			Emit(Mosa.Compiler.x86.X86.Invlpg, Operand.CreateConstant32(0x1000)));
	}

	[Theory]
	[InlineData(0, 0x20, false)]
	[InlineData(4, 0x24, false)]
	[InlineData(5, 0x25, false)]
	[InlineData(8, 0x20, true)]
	[InlineData(12, 0x24, true)]
	[InlineData(13, 0x25, true)]
	[InlineData(15, 0x27, true)]
	public void X64RegisterAddressUsesInvlpgWithValidSibAndRex(int index, byte sib, bool extended)
	{
		var register = new Mosa.Compiler.x64.Architecture().RegisterSet[index];
		var operand = new PhysicalRegisters(false).Allocate64(register);
		var expected = extended
			? new byte[] { 0x41, 0x0F, 0x01, 0x7C, sib, 0x00 }
			: new byte[] { 0x0F, 0x01, 0x7C, sib, 0x00 };

		Assert.Equal(expected, Emit(Mosa.Compiler.x64.X64.Invlpg, operand));
	}

	[Fact]
	public void X64RejectsConstantAddressAtInstructionEmission()
	{
		Assert.Throws<Mosa.Compiler.Common.Exceptions.CompilerException>(() =>
			Emit(Mosa.Compiler.x64.X64.Invlpg, Operand.CreateConstant32(0x1000)));
	}

	private static byte[] Emit(BaseInstruction instruction, Operand operand)
	{
		var block = new BasicBlocks().CreateBlock();
		var node = block.AfterFirst;
		node.SetInstruction(instruction, null, operand);

		using var stream = new MemoryStream();
		var encoder = new OpcodeEncoder(8);
		var linker = (MosaLinker)RuntimeHelpers.GetUninitializedObject(typeof(MosaLinker));
		_ = new CodeEmitter("test", linker, stream, encoder);
		instruction.Emit(node, encoder);
		return stream.ToArray();
	}
}
