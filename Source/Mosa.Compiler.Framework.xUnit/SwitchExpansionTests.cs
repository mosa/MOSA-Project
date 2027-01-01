// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Transforms.Expand;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class SwitchExpansionTests
{
	[Fact]
	public void EmptySwitchFallsThroughWithoutCreatingBlocks()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock(10);
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.Switch, null, Operand.Constant32_0);
		var transform = new Transform { BasicBlocks = blocks };

		Switch.Instance.Transform(context, transform);

		Assert.Equal(2, blocks.Count);
		Assert.Same(IR.Jmp, block.AfterFirst.Instruction);
		Assert.Same(blocks[1], block.AfterFirst.BranchTargets[0]);
		Assert.True(block.AfterFirst.Next.IsBlockEndInstruction);
	}
}
