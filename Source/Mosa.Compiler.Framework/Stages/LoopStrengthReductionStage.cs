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

	private static int ProcessLoop(Loop loop, VirtualRegisters registers, SimpleFastDominance dominance)
	{
		if (loop.Backedges.Count != 1 || loop.Header.PreviousBlocks.Count != 2)
			return 0;

		var backedge = loop.Backedges[0];
		if (backedge.NextBlocks.Count != 1 || backedge.NextBlocks[0] != loop.Header)
			return 0;

		var preheader = loop.Header.PreviousBlocks.Find(block => !loop.LoopBlocks.Contains(block));
		if (preheader == null || !loop.Header.PreviousBlocks.Contains(backedge))
			return 0;

		var count = 0;
		var phis = CollectPHIs(loop.Header);

		foreach (var phi in phis)
		{
			var is32 = phi.Instruction == IR.Phi32;

			if ((!is32 && phi.Instruction != IR.Phi64) || phi.OperandCount != 2 || phi.PhiBlocks == null || phi.PhiBlocks.Count != 2)
				continue;

			var startIndex = phi.PhiBlocks.IndexOf(preheader);
			var backIndex = phi.PhiBlocks.IndexOf(backedge);

			if (startIndex < 0 || backIndex < 0)
				continue;

			var start = phi.GetOperand(startIndex);
			var next = phi.GetOperand(backIndex);

			if (!start.IsResolvedConstant || !next.IsVirtualRegister || !next.IsDefinedOnce)
				continue;

			var update = next.Definitions[0];
			var add = update.Instruction == (is32 ? IR.Add32 : IR.Add64);
			var subtract = update.Instruction == (is32 ? IR.Sub32 : IR.Sub64);

			if ((!add && !subtract) || !loop.LoopBlocks.Contains(update.Block) || (update.Block != backedge && !dominance.IsDominator(update.Block, backedge)))
				continue;

			var variable = update.Operand1;
			var step = update.Operand2;

			if (add && variable.IsResolvedConstant)
				(variable, step) = (step, variable);

			if (variable != phi.Result || !step.IsResolvedConstant)
				continue;

			var recurrences = new Dictionary<ulong, Operand>();
			var uses = new List<Node>(phi.Result.Uses);

			foreach (var multiply in uses)
			{
				if (!loop.LoopBlocks.Contains(multiply.Block) || (multiply.Block != backedge && !dominance.IsDominator(multiply.Block, backedge)))
					continue;

				if (is32 ? multiply.Instruction != IR.MulSigned32 && multiply.Instruction != IR.MulUnsigned32
					: multiply.Instruction != IR.MulSigned64 && multiply.Instruction != IR.MulUnsigned64)
					continue;

				var factor = multiply.Operand1 == phi.Result ? multiply.Operand2 : multiply.Operand1;
				if (!factor.IsResolvedConstant)
					continue;

				var factorValue = is32 ? factor.ConstantUnsigned32 : factor.ConstantUnsigned64;
				var mask = is32 ? uint.MaxValue : ulong.MaxValue;

				if (factorValue <= 1 || factorValue == mask || (factorValue & (factorValue - 1)) == 0)
					continue;

				if (!recurrences.TryGetValue(factorValue, out var derived))
				{
					// IR integer arithmetic wraps at the operand width, including for signed multiplication.
					var initial = unchecked(start.ConstantUnsigned64 * factorValue) & mask;
					var delta = unchecked(step.ConstantUnsigned64 * factorValue) & mask;

					if (subtract)
						delta = unchecked(0UL - delta) & mask;

					derived = registers.Allocate(phi.Result);
					var derivedNext = registers.Allocate(phi.Result);
					var initialOperand = is32 ? Operand.CreateConstant32(initial) : Operand.CreateConstant64(initial);
					var deltaOperand = is32 ? Operand.CreateConstant32(delta) : Operand.CreateConstant64(delta);
					var derivedPhi = new Context(phi).InsertBefore();

					derivedPhi.SetInstruction(is32 ? IR.Phi32 : IR.Phi64, derived, initialOperand, derivedNext);
					derivedPhi.PhiBlocks = new List<BasicBlock> { preheader, backedge };
					backedge.ContextBeforeBranch.AppendInstruction(is32 ? IR.Add32 : IR.Add64, derivedNext, derived, deltaOperand);
					recurrences.Add(factorValue, derived);
				}

				var result = multiply.Result;
				multiply.SetInstruction(is32 ? IR.Move32 : IR.Move64, result, derived);
				count++;
			}
		}
		return count;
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
