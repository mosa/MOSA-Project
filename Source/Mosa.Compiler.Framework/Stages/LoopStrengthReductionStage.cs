// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Analysis;

namespace Mosa.Compiler.Framework.Stages;

/// <summary>
/// Replaces loop-invariant multiples and affine expressions of simple SSA induction variables with additive recurrences.
/// </summary>
public sealed class LoopStrengthReductionStage : BaseMethodCompilerStage
{
	private readonly Counter Reduced = new("LoopStrengthReduction.Reduced");

	protected override void Initialize()
	{
		Register(Reduced);
	}

	protected override void Run()
	{
		if (HasPlatformInstructions || !MethodCompiler.IsInSSAForm || HasProtectedRegions || BasicBlocks.HeadBlocks.Count != 1 || BasicBlocks.PrologueBlock == null)
			return;

		Transform.SetLog(CreateTraceLog(5));
		Transform.TraceInstructions();
		var dominance = new SimpleFastDominance(BasicBlocks, BasicBlocks.PrologueBlock);
		var loops = LoopDetector.FindLoops(BasicBlocks, dominance);
		var reductions = 0;

		foreach (var loop in loops)
		{
			reductions += ProcessLoopCore(loop, MethodCompiler.VirtualRegisters, dominance, Transform);
		}

		Reduced.Increment(reductions);

		if (MosaSettings.CheckMode)
			CheckAllPhiInstructions();

		if (reductions != 0)
		{
			var trace = CreateTraceLog(TraceType.GlobalDebug, "Loop Strength Reduction", 7);
			trace?.Log($"Method: {Method}");
			trace?.Log($"  Reductions: {reductions}");
		}
	}

	private readonly record struct InductionStep(BasicBlock Backedge, Operand Step, bool Subtract);
	private readonly record struct InductionVariable(Node Phi, bool Is32, Operand Start, List<InductionStep> Steps);

	private static int ProcessLoop(Loop loop, VirtualRegisters registers, SimpleFastDominance dominance)
	{
		return ProcessLoopCore(loop, registers, dominance, null);
	}

	private static int ProcessLoopCore(Loop loop, VirtualRegisters registers, SimpleFastDominance dominance, Transform transform)
	{
		if (!TryGetPreheader(loop, out var preheader))
			return 0;

		var count = 0;
		var phis = CollectPHIs(loop.Header);

		foreach (var phi in phis)
		{
			if (TryGetInductionVariable(phi, loop, preheader, dominance, out var induction))
				count += ReduceMultiplications(induction, loop, preheader, registers, dominance, transform);
		}

		return count;
	}

	private static bool TryGetPreheader(Loop loop, out BasicBlock preheader)
	{
		preheader = null;
		if (loop.Backedges.Count == 0 || loop.Header.PreviousBlocks.Count != loop.Backedges.Count + 1)
			return false;

		foreach (var backedge in loop.Backedges)
		{
			if (!loop.Header.PreviousBlocks.Contains(backedge) || backedge.NextBlocks.Count != 1 || backedge.NextBlocks[0] != loop.Header)
				return false;
		}

		preheader = loop.Header.PreviousBlocks.Find(block => !loop.LoopBlocks.Contains(block));
		return preheader != null;
	}

	private static bool TryGetInductionVariable(Node phi, Loop loop, BasicBlock preheader, SimpleFastDominance dominance, out InductionVariable induction)
	{
		induction = default;
		var is32 = phi.Instruction == IR.Phi32;

		if ((!is32 && phi.Instruction != IR.Phi64) || phi.OperandCount != loop.Header.PreviousBlocks.Count || phi.PhiBlocks == null || phi.PhiBlocks.Count != phi.OperandCount)
			return false;

		var startIndex = phi.PhiBlocks.IndexOf(preheader);
		if (startIndex < 0)
			return false;

		var start = phi.GetOperand(startIndex);
		if (!IsAvailableAtPreheader(start, loop, preheader, dominance))
			return false;

		var steps = new List<InductionStep>(loop.Backedges.Count);
		foreach (var backedge in loop.Backedges)
		{
			var backIndex = phi.PhiBlocks.IndexOf(backedge);
			if (backIndex < 0 || !TryGetStep(phi, phi.GetOperand(backIndex), loop, backedge, dominance, is32, out var step))
				return false;
			steps.Add(step);
		}

		induction = new InductionVariable(phi, is32, start, steps);
		return true;
	}

	private static bool TryGetStep(Node phi, Operand next, Loop loop, BasicBlock backedge, SimpleFastDominance dominance, bool is32, out InductionStep inductionStep)
	{
		inductionStep = default;
		if (!next.IsVirtualRegister || !next.IsDefinedOnce)
			return false;

		var update = next.Definitions[0];
		var add = update.Instruction == (is32 ? IR.Add32 : IR.Add64);
		var subtract = update.Instruction == (is32 ? IR.Sub32 : IR.Sub64);
		if ((!add && !subtract) || !ExecutesOnBackedge(update, loop, backedge, dominance))
			return false;

		var variable = update.Operand1;
		var step = update.Operand2;
		if (add && variable.IsResolvedConstant)
			(variable, step) = (step, variable);
		if (variable != phi.Result || !step.IsResolvedConstant)
			return false;

		inductionStep = new InductionStep(backedge, step, subtract);
		return true;
	}

	private static bool ExecutesOnBackedge(Node node, Loop loop, BasicBlock backedge, SimpleFastDominance dominance)
	{
		return loop.LoopBlocks.Contains(node.Block) && (node.Block == backedge || dominance.IsDominator(node.Block, backedge));
	}

	private static int ReduceMultiplications(InductionVariable induction, Loop loop, BasicBlock preheader, VirtualRegisters registers, SimpleFastDominance dominance, Transform transform)
	{
		var count = 0;
		var recurrences = new Dictionary<(ulong Constant, Operand Variable), Operand>();
		var uses = new List<Node>(induction.Phi.Result.Uses);

		foreach (var multiply in uses)
		{
			if (!TryGetFactor(multiply, induction, loop, preheader, dominance, out var factor))
				continue;

			var hasOffset = TryGetAffineOffset(multiply, induction, loop, preheader, dominance, out var affine, out var offset, out var subtractOffset);
			transform?.TraceBefore(multiply, "LoopStrengthReduction");
			Operand derived;
			if (hasOffset)
			{
				derived = CreateRecurrence(induction, factor, preheader, registers, offset, subtractOffset);
				multiply.SetNop();
				var result = affine.Result;
				affine.SetInstruction(induction.Is32 ? IR.Move32 : IR.Move64, result, derived);
				transform?.TraceAfter(affine);
			}
			else
			{
				var key = factor.IsResolvedConstant
					? (induction.Is32 ? factor.ConstantUnsigned32 : factor.ConstantUnsigned64, (Operand)null)
					: (0UL, factor);
				if (!recurrences.TryGetValue(key, out derived))
				{
					derived = CreateRecurrence(induction, factor, preheader, registers, null, false);
					recurrences.Add(key, derived);
				}

				var result = multiply.Result;
				multiply.SetInstruction(induction.Is32 ? IR.Move32 : IR.Move64, result, derived);
				transform?.TraceAfter(multiply);
			}
			count++;
		}

		return count;
	}

	private static bool TryGetFactor(Node multiply, InductionVariable induction, Loop loop, BasicBlock preheader, SimpleFastDominance dominance, out Operand factor)
	{
		factor = null;
		foreach (var step in induction.Steps)
		{
			if (!ExecutesOnBackedge(multiply, loop, step.Backedge, dominance))
				return false;
		}

		if (induction.Is32 ? multiply.Instruction != IR.MulSigned32 && multiply.Instruction != IR.MulUnsigned32
			: multiply.Instruction != IR.MulSigned64 && multiply.Instruction != IR.MulUnsigned64)
			return false;

		factor = multiply.Operand1 == induction.Phi.Result ? multiply.Operand2 : multiply.Operand1;
		if (!IsAvailableAtPreheader(factor, loop, preheader, dominance))
			return false;
		if (!factor.IsResolvedConstant)
			return true;

		var factorValue = induction.Is32 ? factor.ConstantUnsigned32 : factor.ConstantUnsigned64;
		var mask = induction.Is32 ? uint.MaxValue : ulong.MaxValue;
		return factorValue > 1 && factorValue != mask && (factorValue & (factorValue - 1)) != 0;
	}

	private static bool TryGetAffineOffset(Node multiply, InductionVariable induction, Loop loop, BasicBlock preheader, SimpleFastDominance dominance, out Node affine, out Operand offset, out bool subtract)
	{
		affine = null;
		offset = null;
		subtract = false;
		if (!multiply.Result.IsUsedOnce)
			return false;

		var use = multiply.Result.Uses[0];
		var add = use.Instruction == (induction.Is32 ? IR.Add32 : IR.Add64);
		subtract = use.Instruction == (induction.Is32 ? IR.Sub32 : IR.Sub64);
		if (!add && !subtract)
			return false;
		if (subtract && use.Operand1 != multiply.Result)
			return false;

		foreach (var step in induction.Steps)
		{
			if (!ExecutesOnBackedge(use, loop, step.Backedge, dominance))
				return false;
		}

		offset = use.Operand1 == multiply.Result ? use.Operand2 : use.Operand1;
		if (!IsAvailableAtPreheader(offset, loop, preheader, dominance))
			return false;

		affine = use;
		return true;
	}

	private static bool IsAvailableAtPreheader(Operand operand, Loop loop, BasicBlock preheader, SimpleFastDominance dominance)
	{
		if (operand.IsResolvedConstant)
			return true;
		if (!operand.IsVirtualRegister || !operand.IsDefinedOnce)
			return false;

		var block = operand.Definitions[0].Block;
		return !loop.LoopBlocks.Contains(block) && (block == preheader || dominance.IsDominator(block, preheader));
	}

	private static Operand CreateRecurrence(InductionVariable induction, Operand factor, BasicBlock preheader, VirtualRegisters registers, Operand offset, bool subtractOffset)
	{
		var initial = MultiplyInPreheader(induction.Start, factor, induction, preheader, registers);
		if (offset != null)
			initial = AddOffsetInPreheader(initial, offset, subtractOffset, induction, preheader, registers);
		var derived = registers.Allocate(induction.Phi.Result);
		var operands = new List<Operand> { initial };
		var blocks = new List<BasicBlock> { preheader };

		foreach (var step in induction.Steps)
		{
			var delta = MultiplyInPreheader(step.Step, factor, induction, preheader, registers);
			var subtract = step.Subtract;
			if (subtract && delta.IsResolvedConstant)
			{
				var value = unchecked(0UL - delta.ConstantUnsigned64);
				delta = induction.Is32 ? Operand.CreateConstant32(value) : Operand.CreateConstant64(value);
				subtract = false;
			}

			var derivedNext = registers.Allocate(induction.Phi.Result);
			var update = subtract ? (induction.Is32 ? IR.Sub32 : IR.Sub64) : (induction.Is32 ? IR.Add32 : IR.Add64);
			step.Backedge.ContextBeforeBranch.AppendInstruction(update, derivedNext, derived, delta);
			operands.Add(derivedNext);
			blocks.Add(step.Backedge);
		}

		var derivedPhi = new Context(induction.Phi).InsertBefore();
		derivedPhi.SetInstruction(induction.Is32 ? IR.Phi32 : IR.Phi64, derived, operands);
		derivedPhi.PhiBlocks = blocks;
		return derived;
	}

	private static Operand MultiplyInPreheader(Operand left, Operand right, InductionVariable induction, BasicBlock preheader, VirtualRegisters registers)
	{
		if (left.IsResolvedConstant && right.IsResolvedConstant)
		{
			// Integer multiplication wraps at the operand width.
			var value = unchecked(left.ConstantUnsigned64 * right.ConstantUnsigned64);
			return induction.Is32 ? Operand.CreateConstant32(value) : Operand.CreateConstant64(value);
		}

		var result = registers.Allocate(induction.Phi.Result);
		preheader.ContextBeforeBranch.AppendInstruction(induction.Is32 ? IR.MulSigned32 : IR.MulSigned64, result, left, right);
		return result;
	}

	private static Operand AddOffsetInPreheader(Operand value, Operand offset, bool subtract, InductionVariable induction, BasicBlock preheader, VirtualRegisters registers)
	{
		if (value.IsResolvedConstant && offset.IsResolvedConstant)
		{
			var initial = subtract ? unchecked(value.ConstantUnsigned64 - offset.ConstantUnsigned64) : unchecked(value.ConstantUnsigned64 + offset.ConstantUnsigned64);
			return induction.Is32 ? Operand.CreateConstant32(initial) : Operand.CreateConstant64(initial);
		}

		var result = registers.Allocate(induction.Phi.Result);
		var instruction = subtract ? (induction.Is32 ? IR.Sub32 : IR.Sub64) : (induction.Is32 ? IR.Add32 : IR.Add64);
		preheader.ContextBeforeBranch.AppendInstruction(instruction, result, value, offset);
		return result;
	}

	private static List<Node> CollectPHIs(BasicBlock header)
	{
		var phis = new List<Node>();

		for (var node = header.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
		{
			if (node.IsEmptyOrNop)
				continue;
			if (!node.Instruction.IsPhi)
				break;
			phis.Add(node);
		}

		return phis;
	}
}
