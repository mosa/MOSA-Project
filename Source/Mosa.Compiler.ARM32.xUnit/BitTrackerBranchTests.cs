// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework.Stages;
using Xunit;

namespace Mosa.Compiler.ARM32.xUnit;

public class BitTrackerBranchTests
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void FoldsKnownIrBranches(bool taken)
	{
		var blocks = new BasicBlocks();
		var entry = blocks.CreatePrologueBlock();
		var target = blocks.CreateBlock();
		var fallthrough = blocks.CreateBlock();
		var context = new Context(entry);
		context.AppendInstruction(IR.Branch32, ConditionCode.Equal, null, Operand.Constant32_1, taken ? Operand.Constant32_1 : Operand.Constant32_0, target);
		var branch = context.Node;
		context.AppendInstruction(IR.Jmp, fallthrough);
		var jump = context.Node;

		UpdateBranches(blocks);

		Assert.True(branch.IsEmptyOrNop);
		Assert.Same(taken ? target : fallthrough, jump.BranchTarget1);
	}

	private static void UpdateBranches(BasicBlocks blocks)
	{
		var stage = new BitTrackerStage();
		typeof(BaseMethodCompilerStage).GetProperty("BasicBlocks", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, blocks);
		typeof(BitTrackerStage).GetMethod("UpdateBranchInstructions", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stage, null);
	}
}
