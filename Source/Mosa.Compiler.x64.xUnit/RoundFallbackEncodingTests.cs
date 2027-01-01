// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class RoundFallbackEncodingTests
{
	[Fact]
	public void MxcsrStoreEncodesExtendedAndStackBaseRegisters()
	{
		var instruction = Instruction("StoreMxcsr");
		var registers = new PhysicalRegisters(false);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(instruction, null, registers.Allocate64(CPURegister.RAX));
		Assert.Equal(new byte[] { 0x0F, 0xAE, 0x5C, 0x20, 0x00 }, Emit(node));
		node.SetInstruction(instruction, null, registers.Allocate64(CPURegister.R12));
		Assert.Equal(new byte[] { 0x41, 0x0F, 0xAE, 0x5C, 0x24, 0x00 }, Emit(node));
		Assert.True(instruction.IsMemoryWrite);
		Assert.True(instruction.HasUnspecifiedSideEffect);
	}

	[Fact]
	public void ExceptionProbeEncodesExtendedRegistersAndIsSideEffecting()
	{
		var instruction = Instruction("RoundExceptionProbe");
		var registers = new PhysicalRegisters(false);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(instruction, registers.Allocate32(CPURegister.R9), registers.AllocateR4(CPURegister.XMM10));
		Assert.Equal(new byte[] { 0xF3, 0x45, 0x0F, 0x2C, 0xCA }, Emit(node));
		Assert.True(instruction.HasUnspecifiedSideEffect);
	}

	private static BaseInstruction Instruction(string name) => (BaseInstruction)typeof(X64).Assembly
		.GetType("Mosa.Compiler.x64.Intrinsic." + name)
		.GetField("Instance", BindingFlags.Public | BindingFlags.Static).GetValue(null);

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
