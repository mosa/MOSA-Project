// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common;

namespace Mosa.Compiler.Framework.Transforms.Optimizations.Manual.StrengthReduction;

internal static class MagicQuotientRecognition
{
	public static Operand FindUnsigned(Context context, Transform transform, bool is64)
	{
		var dividend = context.Operand1;
		if (!dividend.IsVirtualRegister || !dividend.IsDefinedOnce)
			return null;

		ulong magic;
		uint shift;
		bool add;
		if (is64)
			(magic, shift, add) = DivisionTwiddling.GetMagicNumber(context.Operand2.ConstantUnsigned64);
		else
		{
			var numbers = DivisionTwiddling.GetMagicNumber(context.Operand2.ConstantUnsigned32);
			magic = numbers.M;
			shift = numbers.s;
			add = numbers.a;
		}

		foreach (var candidate in dividend.Uses)
		{
			if (!Start(candidate, is64 ? IR.MulHu64 : IR.MulHu32, dividend, magic))
				continue;

			var node = candidate;
			var high = node.Result;
			var value = high;
			if (add)
			{
				if (!Step(ref node, is64 ? IR.Sub64 : IR.Sub32, dividend, high))
					continue;
				value = node.Result;
				if (!StepConstant(ref node, is64 ? IR.ShiftRight64 : IR.ShiftRight32, value, 1))
					continue;
				value = node.Result;
				if (!Step(ref node, is64 ? IR.Add64 : IR.Add32, value, high))
					continue;
				value = node.Result;
			}

			if (StepConstant(ref node, is64 ? IR.ShiftRight64 : IR.ShiftRight32, value, add ? shift - 1 : shift)
				&& Dominates(node, context.Node, transform.BasicBlocks))
				return node.Result;
		}

		return null;
	}

	public static Operand FindSigned32(Context context, Transform transform)
	{
		var dividend = context.Operand1;
		if (!dividend.IsVirtualRegister || !dividend.IsDefinedOnce)
			return null;

		var divisor = context.Operand2.ConstantSigned32;
		var (magic, shift) = DivisionTwiddling.GetMagicNumber(divisor);
		var signedMagic = unchecked((int)magic);

		foreach (var candidate in dividend.Uses)
		{
			if (!Start(candidate, IR.MulHu32, dividend, magic))
				continue;

			var node = candidate;
			var high = node.Result;
			if (!StepConstant(ref node, IR.ArithShiftRight32, dividend, 31))
				continue;
			var sign = node.Result;
			if (!StepConstant(ref node, IR.And32, sign, magic))
				continue;
			var correction = node.Result;
			if (!Step(ref node, IR.Sub32, high, correction))
				continue;
			var value = node.Result;

			if (signedMagic < 0)
			{
				if (!Step(ref node, IR.Sub32, value, dividend))
					continue;
				value = node.Result;
			}

			if ((divisor > 0 && signedMagic < 0) || (divisor < 0 && signedMagic > 0))
			{
				if (!Step(ref node, divisor > 0 ? IR.Add32 : IR.Sub32, value, dividend))
					continue;
				value = node.Result;
			}

			if (shift > 0)
			{
				if (!StepConstant(ref node, IR.ArithShiftRight32, value, shift))
					continue;
				value = node.Result;
			}

			if (!StepConstant(ref node, IR.ShiftRight32, value, 31))
				continue;
			var rounding = node.Result;
			if (Step(ref node, IR.Add32, value, rounding) && Dominates(node, context.Node, transform.BasicBlocks))
				return node.Result;
		}

		return null;
	}

	private static bool Start(Node node, BaseInstruction instruction, Operand dividend, ulong constant)
	{
		return node.Instruction == instruction && node.Operand1 == dividend && Constant(node.Operand2, constant) && ValidResult(node);
	}

	private static bool Step(ref Node node, BaseInstruction instruction, Operand left, Operand right)
	{
		node = node.Next;
		return node.Instruction == instruction && node.Operand1 == left && node.Operand2 == right && ValidResult(node);
	}

	private static bool StepConstant(ref Node node, BaseInstruction instruction, Operand left, ulong right)
	{
		node = node.Next;
		return node.Instruction == instruction && node.Operand1 == left && Constant(node.Operand2, right) && ValidResult(node);
	}

	private static bool Constant(Operand operand, ulong value) => operand != null && operand.IsResolvedConstant && operand.ConstantUnsigned64 == value;

	private static bool ValidResult(Node node) => node.Result != null && node.Result.IsVirtualRegister && node.Result.IsDefinedOnce;

	private static bool Dominates(Node definition, Node use, Framework.BasicBlocks blocks)
	{
		if (definition.Block == use.Block)
		{
			for (var node = definition.Next; !node.IsBlockEndInstruction; node = node.Next)
				if (node == use)
					return true;

			return false;
		}

		if (blocks == null || blocks.HeadBlocks.Count == 0)
			return false;

		return Reachable(blocks, use.Block, null) && !Reachable(blocks, use.Block, definition.Block);
	}

	private static bool Reachable(Framework.BasicBlocks blocks, BasicBlock target, BasicBlock excluded)
	{
		var visited = new HashSet<BasicBlock>();
		var pending = new Stack<BasicBlock>(blocks.HeadBlocks);
		while (pending.Count != 0)
		{
			var block = pending.Pop();
			if (block == excluded || !visited.Add(block))
				continue;
			if (block == target)
				return true;
			foreach (var next in block.NextBlocks)
				pending.Push(next);
		}

		return false;
	}
}
