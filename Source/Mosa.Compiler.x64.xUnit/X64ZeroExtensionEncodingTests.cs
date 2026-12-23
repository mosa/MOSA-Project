// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64ZeroExtensionEncodingTests
{
	[Theory]
	[InlineData(0, 0, new byte[] { 0x0F, 0xB6, 0xC0 })]
	[InlineData(6, 6, new byte[] { 0x0F, 0xB6, 0xF6 })]
	[InlineData(7, 7, new byte[] { 0x0F, 0xB6, 0xFF })]
	[InlineData(8, 0, new byte[] { 0x44, 0x0F, 0xB6, 0xC0 })]
	[InlineData(0, 8, new byte[] { 0x41, 0x0F, 0xB6, 0xC0 })]
	[InlineData(15, 15, new byte[] { 0x45, 0x0F, 0xB6, 0xFF })]
	public void Movzx8To32Uses32BitDestinationAndCorrectRexBits(int resultCode, int sourceCode, byte[] expected)
	{
		AssertExtension(X64.Movzx8To32, resultCode, sourceCode, expected);
	}

	[Theory]
	[InlineData(0, 0, new byte[] { 0x0F, 0xB7, 0xC0 })]
	[InlineData(6, 6, new byte[] { 0x0F, 0xB7, 0xF6 })]
	[InlineData(7, 7, new byte[] { 0x0F, 0xB7, 0xFF })]
	[InlineData(8, 0, new byte[] { 0x44, 0x0F, 0xB7, 0xC0 })]
	[InlineData(0, 8, new byte[] { 0x41, 0x0F, 0xB7, 0xC0 })]
	[InlineData(15, 15, new byte[] { 0x45, 0x0F, 0xB7, 0xFF })]
	public void Movzx16To32Uses32BitDestinationAndCorrectRexBits(int resultCode, int sourceCode, byte[] expected)
	{
		AssertExtension(X64.Movzx16To32, resultCode, sourceCode, expected);
	}

	private static void AssertExtension(BaseInstruction instruction, int resultCode, int sourceCode, byte[] expected)
	{
		var registers = new PhysicalRegisters(false);
		var result = registers.Allocate32(GetRegister(resultCode));
		var source = registers.Allocate32(GetRegister(sourceCode));
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(instruction, result, source);

		Assert.Equal(expected, Emit(node));
	}

	private static PhysicalRegister GetRegister(int code) => code switch
	{
		0 => CPURegister.RAX,
		6 => CPURegister.RSI,
		7 => CPURegister.RDI,
		8 => CPURegister.R8,
		15 => CPURegister.R15,
		_ => throw new ArgumentOutOfRangeException(nameof(code)),
	};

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
