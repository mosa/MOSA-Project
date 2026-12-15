// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.x86.Transforms.Optimizations.Manual.Rewrite;
using Xunit;

namespace Mosa.Compiler.x86.xUnit;

public class ZeroMoveFlagTests
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ZeroMoveBecomesXorOnlyWhenFlagsAreDead(bool flagsUsed)
	{
		var registers = new VirtualRegisters(true);
		var result = registers.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(X86.Mov32, result, Operand.Constant32_0);
		var move = new Context(context.Node);
		if (flagsUsed)
			context.AppendInstruction(X86.Setcc, ConditionCode.Equal, registers.Allocate32());
		context.AppendInstruction(X86.Ret);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.Window)).SetValue(transform, 10);

		Assert.Equal(!flagsUsed, Mov32ToXor32.Instance.Match(move, transform));
	}

	[Fact]
	public void ZeroMoveDoesNotBecomeXorWhenFlagLivenessIsUnknown()
	{
		var registers = new VirtualRegisters(true);
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(X86.Mov32, registers.Allocate32(), Operand.Constant32_0);
		var move = new Context(context.Node);
		context.AppendInstruction(X86.Ret);

		Assert.False(Mov32ToXor32.Instance.Match(move, new Transform()));
	}

	[Fact]
	public void UnorderedFloatComparisonsDeclareTheirFlagEffects()
	{
		foreach (var instruction in new[] { X86.Ucomiss, X86.Ucomisd })
		{
			Assert.True(instruction.IsZeroFlagModified);
			Assert.True(instruction.IsCarryFlagModified);
			Assert.True(instruction.IsParityFlagModified);
			Assert.True(instruction.IsSignFlagCleared);
			Assert.True(instruction.IsOverflowFlagCleared);
		}
	}
}
