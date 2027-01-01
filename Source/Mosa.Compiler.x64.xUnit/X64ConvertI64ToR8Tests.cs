// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.x64.Transforms.BaseIR;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64ConvertI64ToR8Tests
{
	[Fact]
	public void LoweringUses64BitIntegerConversion()
	{
		var registers = new VirtualRegisters(false);
		var source = registers.Allocate64();
		var result = registers.AllocateR8();
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		var context = new Context(node);
		context.SetInstruction(IR.ConvertI64ToR8, result, source);

		ConvertI64ToR8.Instance.Transform(context, new Transform());

		Assert.Same(X64.Cvtsi2sd64, node.Instruction);
		Assert.Same(result, node.Result);
		Assert.Same(source, node.Operand1);
	}

	[Theory]
	[InlineData(false, false, new byte[] { 0xf2, 0x48, 0x0f, 0x2a, 0xc0 })]
	[InlineData(false, true, new byte[] { 0xf2, 0x49, 0x0f, 0x2a, 0xc1 })]
	[InlineData(true, false, new byte[] { 0xf2, 0x4c, 0x0f, 0x2a, 0xc0 })]
	[InlineData(true, true, new byte[] { 0xf2, 0x4d, 0x0f, 0x2a, 0xc1 })]
	public void EncodingPlacesMandatoryPrefixBeforeRexW(bool extendedResult, bool extendedSource, byte[] expected)
	{
		var registers = new PhysicalRegisters(false);
		var result = registers.AllocateR8(extendedResult ? CPURegister.XMM8 : CPURegister.XMM0);
		var source = registers.Allocate64(extendedSource ? CPURegister.R9 : CPURegister.RAX);
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(X64.Cvtsi2sd64, result, source);
		using var stream = new MemoryStream();
		var encoder = new OpcodeEncoder(8);
		var linker = (MosaLinker)RuntimeHelpers.GetUninitializedObject(typeof(MosaLinker));
		_ = new CodeEmitter("test", linker, stream, encoder);

		node.Instruction.Emit(node, encoder);

		Assert.Equal(expected, stream.ToArray());
	}
}
