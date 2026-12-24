// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Analysis;
using Mosa.Compiler.MosaTypeSystem;

namespace Mosa.Compiler.Framework.Stages;

public sealed class ParameterPromotionStage : BaseMethodCompilerStage
{
	protected override void Run()
	{
		if (!MosaSettings.BasicOptimizations || HasPlatformInstructions || HasProtectedRegions || MethodCompiler.IsInSSAForm || !HasCode)
			return;

		var prologue = BasicBlocks.PrologueBlock;

		if (prologue == null || BasicBlocks.HeadBlocks.Count != 1 || prologue.NextBlocks.Count != 1 || prologue.PreviousBlocks.Count != 0)
			return;

		var startBlock = prologue.NextBlocks[0];
		SimpleFastDominance dominance = null;
		var cycles = new Dictionary<BasicBlock, bool>();
		var entryLoads = new List<(BaseInstruction Instruction, Operand Result, Operand Parameter)>();

		foreach (var parameter in MethodCompiler.Parameters)
		{
			if (parameter.HasParent || parameter.IsParent || parameter.Definitions.Count != 0 || parameter.Element is not (ElementType.I4 or ElementType.U4 or ElementType.I8 or ElementType.U8 or ElementType.I))
				continue;

			var load = MethodCompiler.GetLoadParamInstruction(parameter.Element);
			var store = MethodCompiler.GetStoreParamInstruction(parameter.Element);
			var assigned = false;
			var eligible = true;

			foreach (var use in parameter.Uses)
			{
				if (use.Block == prologue || use.OperandCount == 0 || use.Operand1 != parameter)
				{
					eligible = false;
					break;
				}

				if (use.Instruction == store && use.OperandCount == 2 && use.ResultCount == 0
					&& use.Operand2.Primitive == parameter.Primitive
					&& (use.Operand2.IsVirtualRegister || use.Operand2.IsResolvedConstant && !use.Operand2.IsOnStack))
				{
					assigned = true;
				}
				else if (use.Instruction != load || use.OperandCount != 1 || use.ResultCount != 1
					|| !use.Result.IsVirtualRegister || use.Result.Primitive != parameter.Primitive)
				{
					eligible = false;
					break;
				}
			}

			if (!eligible || !assigned)
				continue;

			dominance ??= new SimpleFastDominance(BasicBlocks, startBlock);
			var uses = parameter.Uses.ToArray();
			BasicBlock placement = null;

			foreach (var use in uses)
			{
				if (dominance.GetImmediateDominator(use.Block) == null)
				{
					eligible = false;
					break;
				}

				if (placement == null)
					placement = use.Block;
				else
					while (placement != use.Block && !dominance.IsDominator(placement, use.Block))
						placement = dominance.GetImmediateDominator(placement);
			}

			if (!eligible)
				continue;

			// Reloading inside a cycle could overwrite an assignment from an earlier iteration.
			while (placement != startBlock && IsInCycle(placement, cycles))
				placement = dominance.GetImmediateDominator(placement);

			var promoted = MethodCompiler.VirtualRegisters.Allocate(parameter);
			var move = MethodCompiler.GetMoveInstruction(parameter.Element);

			if (placement == startBlock && IsInCycle(placement, cycles))
			{
				entryLoads.Add((load, promoted, parameter));
			}
			else
			{
				Node firstUse = null;

				for (var node = placement.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
				{
					if (uses.Contains(node))
					{
						firstUse = node;
						break;
					}
				}

				if (firstUse != null)
					new Context(firstUse).InsertBefore().SetInstruction(load, promoted, parameter);
				else
					placement.ContextBeforeBranch.AppendInstruction(load, promoted, parameter);
			}

			foreach (var use in uses)
			{
				if (use.Instruction == load)
					use.SetInstruction(move, use.Result, promoted);
				else
					use.SetInstruction(move, promoted, use.Operand2);
			}
		}

		if (entryLoads.Count == 0)
			return;

		// SSA skips the prologue; a separate entry avoids reloading on backedges to the original start.
		var entry = new Context(BasicBlocks.CreateBlock());

		foreach (var (instruction, result, parameter) in entryLoads)
			entry.AppendInstruction(instruction, result, parameter);

		entry.AppendInstruction(IR.Jmp, startBlock);
		BasicBlocks.ReplaceBranchTargets(prologue, startBlock, entry.Block);
	}

	private static bool IsInCycle(BasicBlock block, Dictionary<BasicBlock, bool> cycles)
	{
		if (cycles.TryGetValue(block, out var inCycle))
			return inCycle;

		var visited = new HashSet<BasicBlock>();
		var pending = new Stack<BasicBlock>(block.NextBlocks);

		while (pending.Count != 0)
		{
			var current = pending.Pop();

			if (current == block)
				return cycles[block] = true;

			if (visited.Add(current))
				foreach (var next in current.NextBlocks)
					pending.Push(next);
		}

		return cycles[block] = false;
	}
}
