// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Xunit;

namespace Mosa.Compiler.x86.xUnit;

public class ScalarBitEncodingTests
{
	[Fact]
	public void FallbackOpcodesEncodeSse2AndMxcsrForms()
	{
		var type = typeof(X86).Assembly.GetType("Mosa.Compiler.x86.Intrinsic.ScalarBitInstructions");
		BaseInstruction Instruction(string name) => (BaseInstruction)type.GetField(name, BindingFlags.Public | BindingFlags.Static).GetValue(null);
		var registers = new PhysicalRegisters(true);
		var xmm1 = registers.AllocateR8(CPURegister.XMM1);
		var xmm2 = registers.AllocateR8(CPURegister.XMM2);
		var eax = registers.Allocate32(CPURegister.EAX);
		var esp = registers.Allocate32(CPURegister.ESP);
		var node = new BasicBlocks().CreateBlock().AfterFirst;

		node.SetInstruction(Instruction("Shuffle"), xmm1, xmm2, Operand.CreateConstant32(0x55));
		Assert.Equal(new byte[] { 0x66, 0x0F, 0x70, 0xCA, 0x55 }, Encode(node));
		node.SetInstruction(Instruction("Unpack"), xmm1, xmm1, xmm2);
		Assert.Equal(new byte[] { 0x66, 0x0F, 0x62, 0xCA }, Encode(node));
		node.SetInstruction(Instruction("ReadMxcsr"), null, eax);
		Assert.Equal(new byte[] { 0x0F, 0xAE, 0x5C, 0x20, 0 }, Encode(node));
		node.SetInstruction(Instruction("ReadMxcsr"), null, esp);
		Assert.Equal(new byte[] { 0x0F, 0xAE, 0x5C, 0x24, 0 }, Encode(node));
		node.SetInstruction(Instruction("RaiseRoundExceptions"), eax, xmm2);
		Assert.Equal(new byte[] { 0xF3, 0x0F, 0x2C, 0xC2 }, Encode(node));
		Assert.True(node.Instruction.HasUnspecifiedSideEffect);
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
