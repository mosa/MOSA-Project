// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Analysis;

namespace Mosa.Compiler.Framework.Stages;

/// <summary>
/// Loop Range Tracker Stage
/// </summary>
public sealed class LoopRangeTrackerStage : BaseMethodCompilerStage
{
	private readonly Counter RangeDetermined = new("LoopRangeTrackerStage.RangeDetermined");

	private TraceLog Trace;
	private TraceLog GlobalTrace;

	protected override void Initialize()
	{
		Register(RangeDetermined);
	}

	protected override void Run()
	{
		if (HasPlatformInstructions || HasProtectedRegions)
			return;

		// Method is empty - must be a plugged method
		if (BasicBlocks.HeadBlocks.Count != 1)
			return;

		if (BasicBlocks.PrologueBlock == null)
			return;

		if (!MethodCompiler.IsInSSAForm)
			return;

		Trace = CreateTraceLog(5);

		GlobalTrace = CreateTraceLog(TraceType.GlobalDebug, "Loop Range Tracker", 7);

		var loops = LoopDetector.FindLoops(BasicBlocks);

		if (loops.Count == 0)
			return;

		ProcessLoops(loops);
	}

	protected override void Finish()
	{
		Trace = null;
		GlobalTrace = null;
	}

	private void ProcessLoops(List<Loop> loops)
	{
		foreach (var loop in loops)
		{
			ProcessLoop(loop);
		}
	}

	private void ProcessLoop(Loop loop)
	{
		if (loop.Header.PreviousBlocks.Count != 2)
			return;

		for (var node = loop.Header.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
		{
			if (node.IsEmptyOrNop)
				continue;

			if (!node.Instruction.IsPhi)
				return;

			if (node.OperandCount != 2)
				continue;

			if (node.Instruction == IR.Phi32 || node.Instruction == IR.Phi64)
				ProcessNode(node, loop);
		}
	}

	private static BasicBlock GetPreHeaderBlock(Loop loop)
	{
		foreach (var block in loop.Header.PreviousBlocks)
		{
			if (!loop.LoopBlocks.Contains(block))
				return block;
		}

		return null;
	}

	private void ProcessNode(Node node, Loop loop)
	{
		var headerblock = GetPreHeaderBlock(loop);
		if (headerblock == null)
			return;

		// early exits (break/return) bypass the header/backedge checks, so only analyze loops with a single exit
		if (!HasSingleExit(loop))
			return;

		var result = node.Result;
		var x = node.Operand1;
		var y = node.Operand2;

		var b1 = node.PhiBlocks[0];
		var b2 = node.PhiBlocks[1];

		// headerblock is the pre-header (the phi input from outside the loop); the other input is the back-edge value
		if (!x.IsResolvedConstant || b1 != headerblock)
		{
			// swap so that x is the start value and y is the back-edge value
			(x, y, b1, b2) = (y, x, b2, b1);
		}

		if (!x.IsResolvedConstant)
			return;

		if (b1 != headerblock)
			return;

		if (!y.IsDefinedOnce)
			return;

		var d = y.Definitions[0];

		if (!(d.Instruction == IR.Add32
			|| d.Instruction == IR.Add64
			|| d.Instruction == IR.Sub32
			|| d.Instruction == IR.Sub64))
			return;

		var incrementValueOperand = d.Operand2;
		var incrementVariableOperand = d.Operand1;

		if ((d.Instruction == IR.Add32 || d.Instruction == IR.Add64)
			&& incrementVariableOperand.IsResolvedConstant
			&& !incrementValueOperand.IsResolvedConstant)
		{
			(incrementVariableOperand, incrementValueOperand) = (incrementValueOperand, incrementVariableOperand);
		}

		if (d.Result != y)
			return;

		if (incrementVariableOperand != result)
			return;

		if (!incrementValueOperand.IsResolvedConstant)
			return;

		if (!loop.LoopBlocks.Contains(d.Block))
			return;

		var increment = incrementValueOperand.IsInt32 ? incrementValueOperand.ConstantSigned32 : incrementValueOperand.ConstantSigned64;
		if (increment == 0 || increment == long.MinValue)
			return;

		var signedAnalysis = DetermineSignUsage(incrementVariableOperand);

		if (signedAnalysis == SignAnalysis.Unknown || signedAnalysis == SignAnalysis.Both)
			return;

		var signed = signedAnalysis == SignAnalysis.Signed;

		// effective per-iteration step (Sub subtracts the constant)
		var step = (d.Instruction == IR.Sub32 || d.Instruction == IR.Sub64) ? -increment : increment;
		if (step >= short.MaxValue - 1 || step <= short.MinValue + 1)
			return;

		if (!signed && x.ConstantUnsigned64 > long.MaxValue)
			return;

		var start = signed
			? (x.IsInt32 ? x.ConstantSigned32 : x.ConstantSigned64)
			: (long)x.ConstantUnsigned64;
		var minimum = signed ? (result.IsInt32 ? int.MinValue : long.MinValue) : 0;
		var maximum = signed ? (result.IsInt32 ? int.MaxValue : long.MaxValue) : (result.IsInt32 ? uint.MaxValue : long.MaxValue);

		// A backedge test may execute the first step before checking the bound.
		if ((step > 0 && start > maximum - step) || (step < 0 && start < minimum - step))
			return;

		if (step > 0)
		{
			if (DetermineMaxOut(incrementVariableOperand, step, loop, out var end))
			{
				// if the loop exits before the first increment, the variable only holds the start value
				end = Math.Max(end, start);
				ApplyRange(result, start, end, signed, upward: true);
			}
		}
		else
		{
			if (DetermineMinOut(incrementVariableOperand, step, loop, out var end))
			{
				// if the loop exits before the first decrement, the variable only holds the start value
				end = Math.Min(end, start);
				ApplyRange(result, start, end, signed, upward: false);
			}
		}
	}

	/// <summary>
	/// Narrows the result to the range between the start constant and the bound.
	/// upward = true: values run from start up to end; false: from start down to end.
	/// </summary>
	private void ApplyRange(Operand result, long start, long end, bool signed, bool upward)
	{
		if (!signed)
		{
			if (end < 0)
				return;

			if (upward)
			{
				// unsigned increment: values run upward from start and are capped at end
				result.BitValue.NarrowMin((ulong)start).NarrowMax((ulong)end);
			}
			else
			{
				// unsigned decrement: values run downward from start and are floored at end
				result.BitValue.NarrowMax((ulong)start).NarrowMin((ulong)end);
			}

			LogRange(result, start, end);
		}
		else
		{
			// end is clamped to start by the caller, so the range is always ordered
			var low = upward ? start : end;
			var high = upward ? end : start;

			if (low > high)
				return;

			result.BitValue.NarrowSignRange(low, high);

			LogRange(result, low, high);
		}
	}

	/// <summary>
	/// Logs the determined range of a result and counts it.
	/// </summary>
	private void LogRange(Operand result, long start, long end)
	{
		Trace?.Log($"{result}");
		Trace?.Log($"** Start = {start}");
		Trace?.Log($"** End   = {end}");
		Trace?.Log($"{result.BitValue}");

		GlobalTrace?.Log($"Method: {Method}");
		GlobalTrace?.Log($"  {result} range = {start} to {end}");

		RangeDetermined.Increment();
	}

	private enum SignAnalysis
	{ Unknown, Signed, NotSigned, Both };

	private static SignAnalysis DetermineSignUsage(Operand value)
	{
		var signAnalysis = SignAnalysis.Unknown;

		foreach (var use in value.Uses)
		{
			if (!(use.Instruction == IR.Branch32 || use.Instruction == IR.Branch64))
				continue;

			var condition = use.ConditionCode;
			var signed = condition.IsSigned();

			if (signAnalysis == SignAnalysis.Unknown)
			{
				signAnalysis = signed ? SignAnalysis.Signed : SignAnalysis.NotSigned;
			}
			else
			{
				if (signed && signAnalysis == SignAnalysis.Signed)
					continue;

				if (!signed && signAnalysis == SignAnalysis.NotSigned)
					continue;

				return SignAnalysis.Both;
			}
		}

		return signAnalysis;
	}

	/// <summary>
	/// Computes the maximum value of the increment variable when the loop exits on
	/// (variable condition constant), with the loop continuing while the condition is false.
	/// </summary>
	public static long ComputeMaxValue(ConditionCode condition, long constant, long step)
	{
		// the last value that stays in the loop is constant - 1 for '>=' and constant for '>'
		var adj = condition == ConditionCode.GreaterOrEqual
			|| condition == ConditionCode.UnsignedGreaterOrEqual ? -1 : 0;

		return constant + step + adj;
	}

	private static bool HasSingleExit(Loop loop)
	{
		var exits = 0;

		foreach (var block in loop.LoopBlocks)
		{
			foreach (var next in block.NextBlocks)
			{
				if (!loop.LoopBlocks.Contains(next))
					exits++;
			}
		}

		return exits == 1;
	}

	private static bool DetermineMaxOut(Operand incrementVariable, long step, Loop loop, out long max)
	{
		var determined = false;
		max = long.MaxValue;

		// limit to increment values that can not cause overflow
		if (step >= short.MaxValue - 1 || step <= short.MinValue + 1)
			return false;

		foreach (var use in incrementVariable.Uses)
		{
			if (!(use.Instruction == IR.Branch32 || use.Instruction == IR.Branch64))
				continue;

			// only analysis the header or backedge (if only one)
			if (!(use.Block == loop.Header || (loop.Backedges.Count == 1 && loop.Backedges.Contains(use.Block))))
				continue;

			// a conditional branch must have exactly two successors
			if (use.Block.NextBlocks.Count != 2)
				continue;

			var x = use.Operand1;
			var y = use.Operand2;
			var condition = use.ConditionCode;
			var target = use.BranchTarget1;
			var othertarget = target != use.Block.NextBlocks[0]
				? use.Block.NextBlocks[0]
				: use.Block.NextBlocks[1];

			// form: x (variable) {>,>=} y (constant) -> where branch exits loop

			// change form - on branch
			if (loop.LoopBlocks.Contains(target))
			{
				(condition, target, othertarget) = (condition.GetOpposite(), othertarget, target);
			}

			if (loop.LoopBlocks.Contains(target) || !loop.LoopBlocks.Contains(othertarget))
				continue;

			// change form - on condition
			if (!y.IsResolvedConstant)
			{
				(x, y, condition) = (y, x, condition.GetReverse()); // swap operands
			}

			if (condition is not (
				   ConditionCode.Greater
				or ConditionCode.GreaterOrEqual
				or ConditionCode.UnsignedGreater
				or ConditionCode.UnsignedGreaterOrEqual))
				continue;

			if (x != incrementVariable)
				continue;

			if (!y.IsResolvedConstant)
				continue;

			if (condition.IsUnsigned() && (y.IsInt32 ? y.ConstantSigned32 < 0 : y.ConstantSigned64 < 0))
				continue;

			if (y.IsInt32 && (y.ConstantSigned32 >= short.MaxValue - 1 || y.ConstantSigned32 <= short.MinValue + 1))
				continue;

			if (!y.IsInt32 && (y.ConstantSigned64 >= short.MaxValue - 1 || y.ConstantSigned64 <= short.MinValue + 1))
				continue;

			// the loop continues while the comparison is false, so the last value that stays in the loop is
			// y - 1 for '>=' and y for '>'; the exiting value can be one step beyond that
			var value = ComputeMaxValue(condition, y.IsInt32 ? y.ConstantSigned32 : y.ConstantSigned64, step);

			max = Math.Min(max, value);

			determined = true;
		}

		return determined;
	}

	private static bool DetermineMinOut(Operand incrementVariable, long step, Loop loop, out long min)
	{
		var determined = false;
		min = long.MinValue;

		// limit to increment values that can not cause overflow
		if (step >= short.MaxValue - 1 || step <= short.MinValue + 1)
			return false;

		foreach (var use in incrementVariable.Uses)
		{
			if (!(use.Instruction == IR.Branch32 || use.Instruction == IR.Branch64))
				continue;

			// only analysis the header or backedge (if only one)
			if (!(use.Block == loop.Header || (loop.Backedges.Count == 1 && loop.Backedges.Contains(use.Block))))
				continue;

			// a conditional branch must have exactly two successors
			if (use.Block.NextBlocks.Count != 2)
				continue;

			var x = use.Operand1;
			var y = use.Operand2;
			var condition = use.ConditionCode;
			var target = use.BranchTarget1;
			var othertarget = target != use.Block.NextBlocks[0]
				? use.Block.NextBlocks[0]
				: use.Block.NextBlocks[1];

			// form: x (variable) {<,<=} y (constant) -> where branch exits the loop

			// change form - on branch
			if (loop.LoopBlocks.Contains(target))
			{
				(condition, target, othertarget) = (condition.GetOpposite(), othertarget, target); // swap
			}

			if (loop.LoopBlocks.Contains(target) || !loop.LoopBlocks.Contains(othertarget))
				continue;

			// change form - on condition
			if (!y.IsResolvedConstant)
			{
				(x, y, condition) = (y, x, condition.GetReverse()); // swap operands
			}

			if (condition is not (
				   ConditionCode.Less
				or ConditionCode.LessOrEqual
				or ConditionCode.UnsignedLess
				or ConditionCode.UnsignedLessOrEqual))
				continue;

			if (x != incrementVariable)
				continue;

			if (!y.IsResolvedConstant)
				continue;

			if (condition.IsUnsigned() && (y.IsInt32 ? y.ConstantSigned32 < 0 : y.ConstantSigned64 < 0))
				continue;

			if (y.IsInt32 && (y.ConstantSigned32 >= short.MaxValue - 1 || y.ConstantSigned32 <= short.MinValue + 1))
				continue;

			if (!y.IsInt32 && (y.ConstantSigned64 >= short.MaxValue - 1 || y.ConstantSigned64 <= short.MinValue + 1))
				continue;

			var adj = condition == ConditionCode.LessOrEqual
				|| condition == ConditionCode.UnsignedLessOrEqual ? 1 : 0;

			var value = (y.IsInt32 ? y.ConstantSigned32 : y.ConstantSigned64) + step + adj;

			min = Math.Max(min, value);

			determined = true;
		}

		return determined;
	}
}
