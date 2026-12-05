// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Analysis;

namespace Mosa.Compiler.Framework.Stages;

/// <summary>
/// Replaces constant multiples of simple SSA induction variables with additive recurrences.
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
		if (!MethodCompiler.IsInSSAForm || HasProtectedRegions || BasicBlocks.HeadBlocks.Count != 1 || BasicBlocks.PrologueBlock == null)
			return;

		var dominance = new SimpleFastDominance(BasicBlocks, BasicBlocks.PrologueBlock);
		var loops = LoopDetector.FindLoops(BasicBlocks, dominance);

		foreach (var loop in loops)
		{
			Reduced.Increment(ProcessLoop(loop, MethodCompiler.VirtualRegisters, dominance));
		}

		if (MosaSettings.CheckMode)
			CheckAllPhiInstructions();
	}

	private readonly record struct InductionVariable(Node Phi, bool Is32, Operand Start, Operand Step, bool Subtract);

	private static int ProcessLoop(Loop loop, VirtualRegisters registers, SimpleFastDominance dominance)
	{
		if (!TryGetLoopEdges(loop, out var preheader, out var backedge))
			return 0;

		var count = 0;
		var phis = CollectPHIs(loop.Header);

		foreach (var phi in phis)
		{
			if (TryGetInductionVariable(phi, loop, preheader, backedge, dominance, out var induction))
				count += ReduceMultiplications(induction, loop, preheader, backedge, registers, dominance);
		}

		return count;
	}

	private static bool TryGetLoopEdges(Loop loop, out BasicBlock preheader, out BasicBlock backedge)
	{
		preheader = null;
		backedge = null;

		if (loop.Backedges.Count != 1 || loop.Header.PreviousBlocks.Count != 2)
			return false;

		backedge = loop.Backedges[0];
		if (backedge.NextBlocks.Count != 1 || backedge.NextBlocks[0] != loop.Header)
			return false;

		preheader = loop.Header.PreviousBlocks.Find(block => !loop.LoopBlocks.Contains(block));
		return preheader != null && loop.Header.PreviousBlocks.Contains(backedge);
	}

	private static bool TryGetInductionVariable(Node phi, Loop loop, BasicBlock preheader, BasicBlock backedge, SimpleFastDominance dominance, out InductionVariable induction)
	{
		induction = default;
		var is32 = phi.Instruction == IR.Phi32;

		if ((!is32 && phi.Instruction != IR.Phi64) || phi.OperandCount != 2 || phi.PhiBlocks == null || phi.PhiBlocks.Count != 2)
			return false;

		var startIndex = phi.PhiBlocks.IndexOf(preheader);
		var backIndex = phi.PhiBlocks.IndexOf(backedge);

		if (startIndex < 0 || backIndex < 0)
			return false;

		var start = phi.GetOperand(startIndex);
		var next = phi.GetOperand(backIndex);

		if (!start.IsResolvedConstant || !next.IsVirtualRegister || !next.IsDefinedOnce)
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

		induction = new InductionVariable(phi, is32, start, step, subtract);
		return true;
	}

	private static bool ExecutesOnBackedge(Node node, Loop loop, BasicBlock backedge, SimpleFastDominance dominance)
	{
		return loop.LoopBlocks.Contains(node.Block) && (node.Block == backedge || dominance.IsDominator(node.Block, backedge));
	}

	private static int ReduceMultiplications(InductionVariable induction, Loop loop, BasicBlock preheader, BasicBlock backedge, VirtualRegisters registers, SimpleFastDominance dominance)
	{
		var count = 0;
		var recurrences = new Dictionary<ulong, Operand>();
		var uses = new List<Node>(induction.Phi.Result.Uses);

		foreach (var multiply in uses)
		{
			if (!TryGetFactor(multiply, induction, loop, backedge, dominance, out var factor))
				continue;

			if (!recurrences.TryGetValue(factor, out var derived))
			{
				derived = CreateRecurrence(induction, factor, preheader, backedge, registers);
				recurrences.Add(factor, derived);
			}

			var result = multiply.Result;
			multiply.SetInstruction(induction.Is32 ? IR.Move32 : IR.Move64, result, derived);
			count++;
		}

		return count;
	}

	private static bool TryGetFactor(Node multiply, InductionVariable induction, Loop loop, BasicBlock backedge, SimpleFastDominance dominance, out ulong factorValue)
	{
		factorValue = 0;
		if (!ExecutesOnBackedge(multiply, loop, backedge, dominance))
			return false;

		if (induction.Is32 ? multiply.Instruction != IR.MulSigned32 && multiply.Instruction != IR.MulUnsigned32
			: multiply.Instruction != IR.MulSigned64 && multiply.Instruction != IR.MulUnsigned64)
			return false;

		var factor = multiply.Operand1 == induction.Phi.Result ? multiply.Operand2 : multiply.Operand1;
		if (!factor.IsResolvedConstant)
			return false;

		factorValue = induction.Is32 ? factor.ConstantUnsigned32 : factor.ConstantUnsigned64;
		var mask = induction.Is32 ? uint.MaxValue : ulong.MaxValue;
		return factorValue > 1 && factorValue != mask && (factorValue & (factorValue - 1)) != 0;
	}

	private static Operand CreateRecurrence(InductionVariable induction, ulong factor, BasicBlock preheader, BasicBlock backedge, VirtualRegisters registers)
	{
		var mask = induction.Is32 ? uint.MaxValue : ulong.MaxValue;

		// IR integer arithmetic wraps at the operand width, including for signed multiplication.
		var initial = unchecked(induction.Start.ConstantUnsigned64 * factor) & mask;
		var delta = unchecked(induction.Step.ConstantUnsigned64 * factor) & mask;

		if (induction.Subtract)
			delta = unchecked(0UL - delta) & mask;

		var derived = registers.Allocate(induction.Phi.Result);
		var derivedNext = registers.Allocate(induction.Phi.Result);
		var initialOperand = induction.Is32 ? Operand.CreateConstant32(initial) : Operand.CreateConstant64(initial);
		var deltaOperand = induction.Is32 ? Operand.CreateConstant32(delta) : Operand.CreateConstant64(delta);
		var derivedPhi = new Context(induction.Phi).InsertBefore();

		derivedPhi.SetInstruction(induction.Is32 ? IR.Phi32 : IR.Phi64, derived, initialOperand, derivedNext);
		derivedPhi.PhiBlocks = new List<BasicBlock> { preheader, backedge };
		backedge.ContextBeforeBranch.AppendInstruction(induction.Is32 ? IR.Add32 : IR.Add64, derivedNext, derived, deltaOperand);

		return derived;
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
