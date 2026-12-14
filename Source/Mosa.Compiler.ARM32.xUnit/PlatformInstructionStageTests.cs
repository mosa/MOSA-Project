// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework.Stages;
using Xunit;

namespace Mosa.Compiler.ARM32.xUnit;

public class PlatformInstructionStageTests
{
	[Theory]
	[InlineData(typeof(CILDecoderStage))]
	[InlineData(typeof(BitTrackerStage))]
	[InlineData(typeof(IRTransformsStage))]
	[InlineData(typeof(LoopRangeTrackerStage))]
	[InlineData(typeof(LoopStrengthReductionStage))]
	[InlineData(typeof(LoopInvariantCodeMotionStage))]
	[InlineData(typeof(ValueNumberingStage))]
	[InlineData(typeof(SparseConditionalConstantPropagationStage))]
	[InlineData(typeof(EnterSSAStage))]
	[InlineData(typeof(ExitSSAStage))]
	[InlineData(typeof(EdgeSplitStage))]
	[InlineData(typeof(PlatformEdgeSplitStage))]
	[InlineData(typeof(FastBlockOrderingStage))]
	[InlineData(typeof(AdvancedBlockOrderingStage))]
	[InlineData(typeof(NopRemovalStage))]
	[InlineData(typeof(JumpOptimizationStage))]
	[InlineData(typeof(InlineStage))]
	[InlineData(typeof(InlineEvaluationStage))]
	[InlineData(typeof(VirtualRegisterReindexStage))]
	[InlineData(typeof(GreedyRegisterAllocatorStage))]
	[InlineData(typeof(StackLayoutStage))]
	[InlineData(typeof(Stages.StackOffsetFixupStage))]
	[InlineData(typeof(SafePointStage))]
	public void StagesLeavePlatformInstructionsUnchanged(Type stageType)
	{
		var blocks = new BasicBlocks();
		var entry = blocks.CreatePrologueBlock();
		var target = blocks.CreateBlock();
		var fallthrough = blocks.CreateBlock();
		var context = new Context(entry);
		context.AppendInstruction(ARM32.B, ConditionCode.NotEqual, target);
		var branch = context.Node;
		context.AppendInstruction(ARM32.B, ConditionCode.Always, fallthrough);
		var jump = context.Node;

		var methodCompiler = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		methodCompiler.HasPlatformInstructions = true;
		var stage = (BaseMethodCompilerStage)Activator.CreateInstance(stageType);
		typeof(BaseMethodCompilerStage).GetProperty("MethodCompiler", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, methodCompiler);
		typeof(BaseMethodCompilerStage).GetProperty("BasicBlocks", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, blocks);

		stageType.GetMethod("Run", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stage, null);

		Assert.Same(ARM32.B, branch.Instruction);
		Assert.Equal(ConditionCode.NotEqual, branch.ConditionCode);
		Assert.Same(target, branch.BranchTarget1);
		Assert.Same(ARM32.B, jump.Instruction);
		Assert.Same(fallthrough, jump.BranchTarget1);
		Assert.Same(entry, blocks[0]);
		Assert.Same(target, blocks[1]);
		Assert.Same(fallthrough, blocks[2]);
	}
}
