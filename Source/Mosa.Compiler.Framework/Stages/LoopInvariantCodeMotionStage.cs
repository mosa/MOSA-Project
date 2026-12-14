// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using Mosa.Compiler.Common;
using Mosa.Compiler.Framework.Analysis;

namespace Mosa.Compiler.Framework.Stages;

/// <summary>
/// Loop Invariant Code Motion Stage
/// </summary>
public sealed class LoopInvariantCodeMotionStage : BaseMethodCompilerStage
{
	private readonly Counter LandingPadsCount = new("LoopInvariantCodeMotion.LandingPads");
	private readonly Counter CodeMotionCount = new("LoopInvariantCodeMotion.CodeMotion");
	private readonly Counter Methods = new("LoopInvariantCodeMotion.Methods");

	private HashSet<Operand> ParamStoreSet = new();

	private TraceLog Trace;

	protected override void Initialize()
	{
		Register(CodeMotionCount);
		Register(LandingPadsCount);
		Register(Methods);
	}

	protected override void Run()
	{
		if (HasPlatformInstructions || !MethodCompiler.IsInSSAForm)
			return;

		if (HasProtectedRegions)
			return;

		// Method is empty - must be a plugged method
		if (BasicBlocks.HeadBlocks.Count != 1)
			return;

		if (BasicBlocks.PrologueBlock == null)
			return;

		Trace = CreateTraceLog(5);

		ParamStoreSet = CollectParamStores();

		var loops = LoopDetector.FindLoops(BasicBlocks);

		if (loops.Count == 0)
			return;

		if (Trace != null)
		{
			var loopTrace = CreateTraceLog("Loops", 5);

			LoopDetector.DumpLoops(loopTrace, loops);
		}

		SortLoopsByBlockCount(loops);

		FindLoopInvariantInstructions(loops);

		if (CodeMotionCount.Count != 0)
		{
			Methods.Increment();
		}

		if (MosaSettings.CheckMode)
			CheckAllPhiInstructions();
	}

	protected override void Finish()
	{
		ParamStoreSet = null;
	}

	private static void SortLoopsByBlockCount(List<Loop> loops)
	{
		loops.Sort((Loop p1, Loop p2) => p1.LoopBlocks.Count.CompareTo(p2.LoopBlocks.Count));
	}

	private void FindLoopInvariantInstructions(List<Loop> loops)
	{
		foreach (var loop in loops)
		{
			var invariants = FindLoopInvariantInstructions(loop);

			MoveToPreHeader(invariants, loop, loops);
		}
	}

	private List<Node> FindLoopInvariantInstructions(Loop loop)
	{
		var loopBlocks = new HashSet<BasicBlock>(loop.LoopBlocks);
		var candidates = new HashSet<Node>();
		var worklist = new Queue<Node>();
		var invariantsSet = new HashSet<Node>();
		var invariantsList = new List<Node>();

		Trace?.Log($"Loop: {loop.Header}");

		foreach (var block in loop.LoopBlocks)
		{
			for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
			{
				if (node.IsEmptyOrNop)
					continue;

				// note - similar code in ValueNumberingStage::CanAssignValueNumberToExpression()
				if (node.ResultCount != 1
					|| node.OperandCount is 0 or > 2
					|| node.Instruction.IsMemoryWrite
					|| node.Instruction.IsIOOperation
					|| node.Instruction.HasUnspecifiedSideEffect
					|| node.Instruction.HasVariableOperands
					|| !node.Instruction.IsFlowNext
					|| node.Instruction.IgnoreDuringCodeGeneration
					|| IsIntegerDivisionOrRemainder(node.Instruction)
					|| node.Operand1.IsUnresolvedConstant
					|| (node.OperandCount == 2 && node.Operand2.IsUnresolvedConstant)
					|| (node.Instruction.IsMemoryRead && !(node.Instruction.IsParameterLoad && !ParamStoreSet.Contains(node.Operand1))))
					continue;

				candidates.Add(node);
				worklist.Enqueue(node);
			}
		}

		var queued = new HashSet<Node>(candidates);
		while (worklist.Count != 0)
		{
			var node = worklist.Dequeue();
			queued.Remove(node);

			if (!IsInvariant(node.Operand1, loopBlocks, invariantsSet)
				|| (node.OperandCount == 2 && !IsInvariant(node.Operand2, loopBlocks, invariantsSet)))
				continue;

			candidates.Remove(node);
			invariantsSet.Add(node);
			invariantsList.Add(node);
			Trace?.Log($"  {node}");

			if (node.Result != null)
			{
				foreach (var use in node.Result.Uses)
				{
					if (candidates.Contains(use) && queued.Add(use))
						worklist.Enqueue(use);
				}
			}
		}

		return invariantsList;
	}

	private static bool IsIntegerDivisionOrRemainder(BaseInstruction instruction)
	{
		return instruction == IR.DivSigned32
			|| instruction == IR.DivSigned64
			|| instruction == IR.DivUnsigned32
			|| instruction == IR.DivUnsigned64
			|| instruction == IR.RemSigned32
			|| instruction == IR.RemSigned64
			|| instruction == IR.RemUnsigned32
			|| instruction == IR.RemUnsigned64;
	}

	private static bool IsInvariant(Operand operand, HashSet<BasicBlock> loopBlocks, HashSet<Node> invariants)
	{
		// constant
		if (operand.IsResolvedConstant)
			return true;

		if (operand.IsVirtualRegister && operand.IsDefinedOnce)
		{
			var def = operand.Definitions[0];

			// defined is invariant instruction
			if (/*invariants != null &&*/ invariants.Contains(def))
				return true;

			// defined outside of the loop
			if (!loopBlocks.Contains(def.Block))
				return true;
		}

		return false;
	}

	private BasicBlock CreatePreHeader(Loop loop)
	{
		var header = loop.Header;

		// Create pre-header block
		var landingpadBlock = BasicBlocks.CreateBlock();
		var landingpad = new Context(landingpadBlock);

		var previousBlocks = new List<BasicBlock>(header.PreviousBlocks);

		foreach (var previous in previousBlocks)
		{
			if (!loop.Backedges.Contains(previous))
			{
				BasicBlocks.ReplaceBranchTargets(previous, header, landingpadBlock);
			}
		}

		// Update and create PHIs in loop header and landing pads
		for (var node = header.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
		{
			if (node.IsEmptyOrNop)
				continue;

			if (!node.Instruction.IsPhi)
				break;

			var landingpadSourceBlocks = new List<BasicBlock>(node.OperandCount);
			var landingpadSourceOperands = new List<Operand>(node.OperandCount);
			var headerSourceBlocks = new List<BasicBlock>(node.OperandCount);
			var headerSourceOperands = new List<Operand>(node.OperandCount);

			var transitionOperand = MethodCompiler.VirtualRegisters.Allocate(node.Result);

			headerSourceBlocks.Add(landingpadBlock);
			headerSourceOperands.Add(transitionOperand);

			for (var i = 0; i < node.PhiBlocks.Count; i++)
			{
				var sourceOperand = node.GetOperand(i);
				var sourceBlock = node.PhiBlocks[i];

				if (loop.Backedges.Contains(sourceBlock))
				{
					Debug.Assert(loop.LoopBlocks.Contains(sourceBlock));

					headerSourceBlocks.Add(sourceBlock);
					headerSourceOperands.Add(sourceOperand);
				}
				else
				{
					Debug.Assert(!loop.LoopBlocks.Contains(sourceBlock));

					landingpadSourceBlocks.Add(sourceBlock);
					landingpadSourceOperands.Add(sourceOperand);
				}
			}

			landingpad.AppendInstruction(node.Instruction, transitionOperand, landingpadSourceOperands);
			landingpad.PhiBlocks = landingpadSourceBlocks;

			node.SetInstruction(node.Instruction, node.Result, headerSourceOperands);
			node.PhiBlocks = headerSourceBlocks;
		}

		landingpad.AppendInstruction(IR.Jmp, header);

		LandingPadsCount.Increment();

		return landingpadBlock;
	}

	private void MoveToPreHeader(List<Node> nodes, Loop loop, List<Loop> loops)
	{
		if (nodes.Count == 0)
			return;

		if (loop.Header.PreviousBlocks.Count == 0)
			return; // special case - a pre-header can not be made because the loop header is already the first block

		var entryBlocks = loop.Header.PreviousBlocks.Where(block => !loop.Backedges.Contains(block)).ToArray();
		var preheader = CreatePreHeader(loop);

		foreach (var enclosingLoop in loops)
		{
			if (enclosingLoop != loop && enclosingLoop.LoopBlocks.Contains(loop.Header)
				&& entryBlocks.Any(enclosingLoop.LoopBlocks.Contains))
			{
				enclosingLoop.AddNode(preheader);
			}
		}

		var at = preheader.BeforeLast;

		while (at.IsEmpty || at.Instruction != IR.Jmp)
		{
			at = at.Previous;
		}

		at = at.Previous;

		foreach (var node in nodes)
		{
			at.MoveFrom(node);
			at = node;
		}

		CodeMotionCount.Increment(nodes.Count);
	}

	private HashSet<Operand> CollectParamStores()
	{
		var paramSet = new HashSet<Operand>();

		foreach (var block in BasicBlocks)
		{
			for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
			{
				if (node.IsEmptyOrNop)
					continue;

				if (node.Instruction.IsParameterStore)
				{
					paramSet.AddIfNew(node.Operand1);
				}
			}
		}

		return paramSet;
	}
}
