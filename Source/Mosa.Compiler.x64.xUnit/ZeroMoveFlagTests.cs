// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.x64.Transforms.Optimizations.Manual.Rewrite;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class ZeroMoveFlagTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ZeroMoveDoesNotReplaceLiveComparisonFlags(bool is64Bit)
	{
		var registers = new VirtualRegisters(false);
		var result = is64Bit ? registers.Allocate64() : registers.Allocate32();
		var condition = registers.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(is64Bit ? X64.Mov64 : X64.Mov32, result, is64Bit ? Operand.Constant64_0 : Operand.Constant32_0);
		var move = new Context(context.Node);
		context.AppendInstruction(X64.CMov32, ConditionCode.NotEqual, condition, condition, condition);
		context.AppendInstruction(X64.Ret);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.Window)).SetValue(transform, 10);

		var rewrite = is64Bit ? (BaseTransform)Mov64ToXor64.Instance : Mov32ToXor32.Instance;
		Assert.False(rewrite.Match(move, transform));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ZeroMoveCanBecomeXorWhenFlagsAreDead(bool is64Bit)
	{
		var registers = new VirtualRegisters(false);
		var result = is64Bit ? registers.Allocate64() : registers.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(is64Bit ? X64.Mov64 : X64.Mov32, result, is64Bit ? Operand.Constant64_0 : Operand.Constant32_0);
		var move = new Context(context.Node);
		context.AppendInstruction(X64.Ret);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.Window)).SetValue(transform, 10);

		var rewrite = is64Bit ? (BaseTransform)Mov64ToXor64.Instance : Mov32ToXor32.Instance;
		Assert.True(rewrite.Match(move, transform));
		rewrite.Transform(move, transform);
		Assert.Same(is64Bit ? X64.Xor64 : X64.Xor32, move.Instruction);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ZeroMoveDoesNotBecomeXorWhenFlagLivenessIsUnknown(bool is64Bit)
	{
		var registers = new VirtualRegisters(false);
		var result = is64Bit ? registers.Allocate64() : registers.Allocate32();
		var context = new Context(new BasicBlocks().CreateBlock().AfterFirst);
		context.SetInstruction(is64Bit ? X64.Mov64 : X64.Mov32, result, is64Bit ? Operand.Constant64_0 : Operand.Constant32_0);
		var move = new Context(context.Node);
		context.AppendInstruction(X64.Ret);

		var rewrite = is64Bit ? (BaseTransform)Mov64ToXor64.Instance : Mov32ToXor32.Instance;
		Assert.False(rewrite.Match(move, new Transform()));
	}

	[Fact]
	public void UnorderedFloatComparisonsDeclareTheirFlagEffects()
	{
		foreach (var instruction in new[] { X64.Ucomiss, X64.Ucomisd })
		{
			Assert.True(instruction.IsZeroFlagModified);
			Assert.True(instruction.IsCarryFlagModified);
			Assert.True(instruction.IsParityFlagModified);
			Assert.True(instruction.IsSignFlagCleared);
			Assert.True(instruction.IsOverflowFlagCleared);
		}
	}
}
