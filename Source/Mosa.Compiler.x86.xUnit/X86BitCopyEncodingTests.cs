// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.x86.Transforms.BaseIR;
using Xunit;

namespace Mosa.Compiler.x86.xUnit;

public class X86BitCopyEncodingTests
{
	[Fact]
	public void SingleBitCopiesEncodeTheirRegisterDirections()
	{
		var registers = new PhysicalRegisters(true);
		var eax = registers.Allocate32(CPURegister.EAX);
		var ecx = registers.Allocate32(CPURegister.ECX);
		var xmm3 = registers.AllocateR4(CPURegister.XMM3);
		var xmm5 = registers.AllocateR4(CPURegister.XMM5);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);

		context.SetInstruction(IR.BitCopy32ToR4, xmm3, eax);
		BitCopy32ToR4.Instance.Transform(context, new Transform());
		Assert.Equal(new byte[] { 0x66, 0x0F, 0x6E, 0xD8 }, Encode(context.Node));

		context.SetInstruction(IR.BitCopy32ToR4, xmm5, ecx);
		BitCopy32ToR4.Instance.Transform(context, new Transform());
		Assert.Equal(new byte[] { 0x66, 0x0F, 0x6E, 0xE9 }, Encode(context.Node));

		context.SetInstruction(IR.BitCopyR4To32, eax, xmm3);
		BitCopyR4To32.Instance.Transform(context, new Transform());
		Assert.Equal(new byte[] { 0x66, 0x0F, 0x7E, 0xD8 }, Encode(context.Node));

		context.SetInstruction(IR.BitCopyR4To32, ecx, xmm5);
		BitCopyR4To32.Instance.Transform(context, new Transform());
		Assert.Equal(new byte[] { 0x66, 0x0F, 0x7E, 0xE9 }, Encode(context.Node));
	}

	[Fact]
	public void DoubleBitCopiesLowerAndEncodeBothHalves()
	{
		var virtualRegisters = new VirtualRegisters(true);
		var physicalRegisters = new PhysicalRegisters(true);
		var transform = CreateTransform(virtualRegisters);
		var input = virtualRegisters.Allocate64();
		var result = virtualRegisters.AllocateR8();
		var eax = physicalRegisters.Allocate32(CPURegister.EAX);
		var edx = physicalRegisters.Allocate32(CPURegister.EDX);
		var xmm3 = physicalRegisters.AllocateR8(CPURegister.XMM3);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		var first = context.Node;

		context.SetInstruction(IR.BitCopy64ToR8, result, input);
		BitCopy64ToR8.Instance.Transform(context, transform);
		var insert = first.Next;

		Assert.Same(X86.Movdssi32, first.Instruction);
		Assert.Same(input.Low, first.Operand1);
		Assert.Same(X86.Pinsrd32, insert.Instruction);
		Assert.Same(result, first.Result);
		Assert.Same(result, insert.Result);
		Assert.Same(result, insert.Operand1);
		Assert.Same(input.High, insert.Operand2);
		Assert.Equal(1u, insert.Operand3.ConstantUnsigned32);

		first.Result = xmm3;
		first.Operand1 = eax;
		insert.Result = xmm3;
		insert.Operand1 = xmm3;
		insert.Operand2 = edx;
		Assert.Equal(new byte[] { 0x66, 0x0F, 0x6E, 0xD8 }, Encode(first));
		Assert.Equal(new byte[] { 0x66, 0x0F, 0x3A, 0x22, 0xDA, 0x01 }, Encode(insert));

		var wideResult = virtualRegisters.Allocate64();
		context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		first = context.Node;
		context.SetInstruction(IR.BitCopyR8To64, wideResult, result);
		BitCopyR8To64.Instance.Transform(context, transform);
		var extract = first.Next;

		Assert.Same(X86.Movdi32ss, first.Instruction);
		Assert.Same(wideResult.Low, first.Result);
		Assert.Same(result, first.Operand1);
		Assert.Same(X86.Pextrd32, extract.Instruction);
		Assert.Same(wideResult.High, extract.Result);
		Assert.Same(result, extract.Operand1);
		Assert.Equal(1u, extract.Operand2.ConstantUnsigned32);

		first.Result = eax;
		first.Operand1 = xmm3;
		extract.Result = edx;
		extract.Operand1 = xmm3;
		Assert.Equal(new byte[] { 0x66, 0x0F, 0x7E, 0xD8 }, Encode(first));
		Assert.Equal(new byte[] { 0x66, 0x0F, 0x3A, 0x16, 0xDA, 0x01 }, Encode(extract));
	}

	private static Transform CreateTransform(VirtualRegisters registers)
	{
		var compiler = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		var flags = BindingFlags.Instance | BindingFlags.NonPublic;

		typeof(MethodCompiler).GetField("<Is32BitPlatform>k__BackingField", flags).SetValue(compiler, true);
		typeof(MethodCompiler).GetField("<VirtualRegisters>k__BackingField", flags).SetValue(compiler, registers);
		var transform = new Transform();
		transform.SetMethodCompiler(compiler);
		return transform;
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
