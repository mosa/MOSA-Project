// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.x86.Transforms.BaseIR;
using Xunit;

namespace Mosa.Compiler.x86.xUnit;

public class X86BitCopyDirectionTests
{
	[Fact]
	public void R4To32UsesXmmToGeneralPurposeMovd()
	{
		var registers = new VirtualRegisters(true);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(IR.BitCopyR4To32, registers.Allocate32(), registers.AllocateR4());

		BitCopyR4To32.Instance.Transform(context, new Transform());

		Assert.Same(X86.Movdi32ss, context.Node.Instruction);
	}

	[Fact]
	public void I32ToR4UsesGeneralPurposeToXmmMovd()
	{
		var registers = new VirtualRegisters(true);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(IR.BitCopy32ToR4, registers.AllocateR4(), registers.Allocate32());

		BitCopy32ToR4.Instance.Transform(context, new Transform());

		Assert.Same(X86.Movdssi32, context.Node.Instruction);
	}
}
