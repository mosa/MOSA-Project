// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.Optimizations.Manual;

public abstract class MultiplyConsolidation : BaseTransform
{
	private readonly BaseInstruction move;
	private readonly BaseInstruction[] constantMoves;
	private readonly bool matchOne;

	private protected MultiplyConsolidation(BaseInstruction instruction, BaseInstruction move, bool matchOne, params BaseInstruction[] constantMoves)
		: base(instruction, TransformType.Manual | TransformType.Optimization)
	{
		this.move = move;
		this.matchOne = matchOne;
		this.constantMoves = constantMoves;
	}

	public override bool Match(Context context, Transform transform)
	{
		if (transform.AreCPURegistersAllocated || context.Node.IsSetFlags)
			return false;

		var constantOnLeft = TryGetConstant(context.Operand1, out var definition);
		if (!constantOnLeft)
		{
			definition = null;
			TryGetConstant(context.Operand2, out definition);
		}

		if (definition == null || context.Result == definition.Result)
			return false;

		var source = constantOnLeft ? context.Operand2 : context.Operand1;
		return context.Result.Primitive == definition.Result.Primitive
			&& context.Result.Primitive == source.Primitive
			&& context.Result != source;
	}

	public override void Transform(Context context, Transform transform)
	{
		var constantOnLeft = TryGetConstant(context.Operand1, out var definition);
		if (!constantOnLeft)
		{
			definition = null;
			TryGetConstant(context.Operand2, out definition);
		}

		var source = constantOnLeft ? context.Operand2 : context.Operand1;
		var result = context.Result;
		var removeDefinition = definition.Result.Uses.Count == 1;
		if (matchOne)
			context.SetInstruction(move, result, source);
		else
			context.SetInstruction(move, result, result.IsInt32 ? Operand.Constant32_0 : Operand.Constant64_0);

		if (removeDefinition)
			definition.SetNop();
	}

	private bool TryGetConstant(Operand operand, out Node definition)
	{
		definition = null;
		if (!operand.IsVirtualRegister || !operand.IsDefinedOnce)
			return false;

		definition = operand.Definitions[0];
		if (Array.IndexOf(constantMoves, definition.Instruction) < 0 || !definition.Operand1.IsResolvedConstant)
		{
			definition = null;
			return false;
		}

		if (matchOne ? !definition.Operand1.IsConstantOne : !definition.Operand1.IsConstantZero)
		{
			definition = null;
			return false;
		}

		if (definition.Result.Uses.Count != 1)
		{
			definition = null;
			return false;
		}

		return true;
	}
}

public sealed class Mul32Mov32ByZero : MultiplyConsolidation
{
	public static readonly Mul32Mov32ByZero Instance = new();
	private Mul32Mov32ByZero() : base(ARM64.Mul32, ARM64.Mov32, false, ARM64.Movw32, ARM64.Mov32) { }
}

public sealed class Mul64Mov64ByZero : MultiplyConsolidation
{
	public static readonly Mul64Mov64ByZero Instance = new();
	private Mul64Mov64ByZero() : base(ARM64.Mul64, ARM64.Mov64, false, ARM64.Movw64, ARM64.Mov64) { }
}

public sealed class Mul32Mov32ByOne : MultiplyConsolidation
{
	public static readonly Mul32Mov32ByOne Instance = new();
	private Mul32Mov32ByOne() : base(ARM64.Mul32, ARM64.Mov32, true, ARM64.Movw32, ARM64.Mov32) { }
}

public sealed class Mul64Mov64ByOne : MultiplyConsolidation
{
	public static readonly Mul64Mov64ByOne Instance = new();
	private Mul64Mov64ByOne() : base(ARM64.Mul64, ARM64.Mov64, true, ARM64.Movw64, ARM64.Mov64) { }
}
