// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Stages;
using Xunit;

namespace Mosa.Compiler.x86.xUnit;

public class SafePointStageTests
{
	[Fact]
	public void X86BackedgeSafepoint_RecordsPollInstructionOffset()
	{
		var blocks = new BasicBlocks();
		var header = blocks.CreateBlock();
		var backedge = blocks.CreateBlock();
		backedge.AfterFirst.SetInstruction(IR.Jmp, header);
		var loop = new Loop(header, backedge);
		loop.AddNode(header);
		loop.AddNode(backedge);

		var stage = new SafePointStage();
		SetStageProperty(stage, "BasicBlocks", blocks);
		SetStageProperty(stage, "Architecture", new Architecture());
		InvokeStage(stage, "InsertSafePointsAtBackedges", new List<Loop> { loop });

		var marker = backedge.AfterFirst.BranchTarget1.AfterFirst;
		var poll = marker.Next;
		Assert.Same(IR.SafePoint, marker.Instruction);
		Assert.Same(X86.GCPoll, poll.Instruction);
		Assert.Equal(SafePointStage.GCPollPageAddress, poll.Operand2.ConstantUnsigned32);
		poll.Offset = 123;
		var getOffset = typeof(SafePointLayoutStage).GetMethod("GetNextCodeOffset", BindingFlags.Static | BindingFlags.NonPublic);
		Assert.Equal(123, getOffset.Invoke(null, new object[] { marker }));
	}

	private static void SetStageProperty(SafePointStage stage, string name, object value)
	{
		var property = typeof(BaseMethodCompilerStage).GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic);
		property.SetValue(stage, value);
	}

	private static void InvokeStage(SafePointStage stage, string name, params object[] arguments)
	{
		var method = typeof(SafePointStage).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic);
		method.Invoke(stage, arguments);
	}
}
