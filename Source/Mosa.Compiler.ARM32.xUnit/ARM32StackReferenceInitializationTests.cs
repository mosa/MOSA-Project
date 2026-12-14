// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.ARM32;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Xunit;

namespace Mosa.Compiler.ARM32.xUnit;

public class ARM32StackReferenceInitializationTests
{
	[Theory]
	[InlineData(-4, new uint[] { 0xE92D5000, 0xE3A0C000, 0xE50BC004, 0xE8BD5000 })]
	[InlineData(0, new uint[] { 0xE92D5000, 0xE3A0C000, 0xE58BC000, 0xE8BD5000 })]
	[InlineData(4095, new uint[] { 0xE92D5000, 0xE3A0C000, 0xE58BCFFF, 0xE8BD5000 })]
	[InlineData(-4096, new uint[] { 0xE92D5000, 0xE3A0C000, 0xE301E000, 0xE70BC00E, 0xE8BD5000 })]
	[InlineData(4096, new uint[] { 0xE92D5000, 0xE3A0C000, 0xE301E000, 0xE78BC00E, 0xE8BD5000 })]
	[InlineData(int.MinValue, new uint[] { 0xE92D5000, 0xE3A0C000, 0xE300E000, 0xE348E000, 0xE70BC00E, 0xE8BD5000 })]
	public void ZeroStackReferenceEmitsPreservedRegistersAndCorrectOffset(int offset, uint[] expected)
	{
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block);
		var architecture = new Architecture();
		var frame = new PhysicalRegisters(true).Allocate32(CPURegister.FP);

		architecture.InsertZeroStackReference(context, frame, offset);

		using var stream = new MemoryStream();
		var encoder = architecture.GetOpcodeEncoder();
		var linker = (MosaLinker)RuntimeHelpers.GetUninitializedObject(typeof(MosaLinker));
		_ = new CodeEmitter("test", linker, stream, encoder);
		for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
		{
			if (!node.IsEmptyOrNop)
				node.Instruction.Emit(node, encoder);
		}

		var bytes = stream.ToArray();
		Assert.Equal(expected.Length * sizeof(uint), bytes.Length);
		for (var i = 0; i < expected.Length; i++)
			Assert.Equal(expected[i], BitConverter.ToUInt32(bytes, i * sizeof(uint)));
	}

	[Fact]
	public void ZeroStackReferenceRejectsOtherBaseRegisters()
	{
		var context = new Context(new BasicBlocks().CreateBlock());
		var register = new PhysicalRegisters(true).Allocate32(CPURegister.SP);

		Assert.Throws<CompilerException>(() => new Architecture().InsertZeroStackReference(context, register, -4));
	}
}
