// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class InvlpgEncodingTests
{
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
		var register = new Architecture().RegisterSet[index];
		var operand = new PhysicalRegisters(false).Allocate64(register);
		var expected = extended
			? new byte[] { 0x41, 0x0F, 0x01, 0x7C, sib, 0x00 }
			: new byte[] { 0x0F, 0x01, 0x7C, sib, 0x00 };
		Assert.Equal(expected, Emit(X64.Invlpg, operand));
	}

	[Fact]
	public void X64RejectsConstantAddressAtInstructionEmission()
	{
		Assert.Throws<Mosa.Compiler.Common.Exceptions.CompilerException>(() =>
			Emit(X64.Invlpg, Operand.CreateConstant32(0x1000)));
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
