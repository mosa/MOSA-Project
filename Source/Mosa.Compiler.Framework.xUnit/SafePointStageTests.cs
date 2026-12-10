// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework.Stages;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class SafePointStageTests
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void BackedgeSafepoint_PreservesControlFlowAndLiveRoots(bool conditionalBackedge)
	{
		var architecture = new Mosa.Compiler.x64.Architecture();
		var blocks = new BasicBlocks();
		var header = blocks.CreateBlock();
		var backedge = blocks.CreateBlock();
		var exit = blocks.CreateBlock();
		var physicalRegisters = new PhysicalRegisters(false);
		var root = physicalRegisters.AllocateObject(architecture.RegisterSet[0]);
		header.AfterFirst.SetInstruction(IR.Move64, null, root);
		var branch = backedge.AfterFirst;
		branch.SetInstruction(IR.Branch32, ConditionCode.Equal, null, Operand.Constant32_0, Operand.Constant32_1, conditionalBackedge ? header : exit);
		var context = new Context(branch);
		context.AppendInstruction(IR.Jmp, conditionalBackedge ? exit : header);
		var jump = context.Node;
		var backedgeBranch = conditionalBackedge ? branch : jump;
		var exitBranch = conditionalBackedge ? jump : branch;
		var loop = new Loop(header, backedge);
		loop.AddNode(header);
		loop.AddNode(backedge);

		var stage = new SafePointStage();
		SetStageProperty(stage, "BasicBlocks", blocks);
		SetStageProperty(stage, "Architecture", architecture);
		InvokeStage(stage, "InsertSafePointsAtBackedges", new List<Loop> { loop, loop });

		Assert.Equal(4, blocks.Count);
		var split = backedgeBranch.BranchTarget1;
		Assert.Contains(split, backedge.NextBlocks);
		Assert.DoesNotContain(header, backedge.NextBlocks);
		Assert.Contains(header, split.NextBlocks);
		Assert.Contains(split, header.PreviousBlocks);
		var safePoint = split.AfterFirst;
		Assert.Same(IR.SafePoint, safePoint.Instruction);
		Assert.Same(Mosa.Compiler.x64.X64.GCPoll, safePoint.Next.Instruction);
		Assert.Same(Mosa.Compiler.x64.X64.Jmp, safePoint.Next.Next.Instruction);
		Assert.Same(header, safePoint.Next.Next.BranchTarget1);

		Assert.Same(exit, exitBranch.BranchTarget1);
		Assert.Contains(exit, backedge.NextBlocks);
		InvokeStage(stage, "AnnotateSafePoints");
		Assert.Equal(1u << root.Register.Index, safePoint.Operand1.ConstantUnsigned32);
		Assert.Equal(1u << root.Register.Index, safePoint.Operand2.ConstantUnsigned32);
	}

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
		SetStageProperty(stage, "Architecture", new Mosa.Compiler.x86.Architecture());
		InvokeStage(stage, "InsertSafePointsAtBackedges", new List<Loop> { loop });

		var marker = backedge.AfterFirst.BranchTarget1.AfterFirst;
		var poll = marker.Next;
		Assert.Same(IR.SafePoint, marker.Instruction);
		Assert.Same(Mosa.Compiler.x86.X86.GCPoll, poll.Instruction);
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
