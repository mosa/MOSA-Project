// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64PortEncodingTests
{
	[Fact]
	public void WordIoUsesCorrectRegisterAndImmediateOpcodes()
	{
		var registers = new PhysicalRegisters(false);
		var port = registers.Allocate32(CPURegister.RDX);
		var value = registers.Allocate32(CPURegister.RAX);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(X64.Out16, null, port, value);
		Assert.Equal(new byte[] { 0x66, 0xEF }, Emit(node));
		node.SetInstruction(X64.Out16, null, Operand.CreateConstant32(0x80), value);
		Assert.Equal(new byte[] { 0x66, 0xE7, 0x80 }, Emit(node));
		node.SetInstruction(X64.In16, value, port);
		Assert.Equal(new byte[] { 0x66, 0xED }, Emit(node));
		node.SetInstruction(X64.In16, value, Operand.CreateConstant32(0x80));
		Assert.Equal(new byte[] { 0x66, 0xE5, 0x80 }, Emit(node));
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
