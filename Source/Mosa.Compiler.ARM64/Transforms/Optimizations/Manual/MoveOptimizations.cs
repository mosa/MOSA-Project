// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.Optimizations.Manual;

public abstract class MoveCoalescing : BaseTransform
{
	private protected MoveCoalescing(BaseInstruction instruction)
		: base(instruction, TransformType.Manual | TransformType.Optimization)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		if (transform.AreCPURegistersAllocated)
			return false;

		if (!context.Result.IsVirtualRegister || !context.Operand1.IsVirtualRegister)
			return false;

		if (context.Result.Primitive != context.Operand1.Primitive)
			return false;

		if (!context.Result.IsDefinedOnce || !context.Operand1.IsDefinedOnce || !context.Operand1.IsUsedOnce)
			return false;

		var definition = context.Operand1.Definitions[0];
		return definition.Instruction == context.Instruction
			&& definition.Result.Primitive == definition.Operand1.Primitive
			&& definition.Operand1.IsVirtualRegister;
	}

	public override void Transform(Context context, Transform transform)
	{
		context.Operand1 = context.Operand1.Definitions[0].Operand1;
	}
}

public sealed class Mov32Coalescing : MoveCoalescing
{
	public static readonly Mov32Coalescing Instance = new();
	private Mov32Coalescing() : base(ARM64.Mov32) { }
}

public sealed class Mov64Coalescing : MoveCoalescing
{
	public static readonly Mov64Coalescing Instance = new();
	private Mov64Coalescing() : base(ARM64.Mov64) { }
}

public sealed class FMov32Coalescing : MoveCoalescing
{
	public static readonly FMov32Coalescing Instance = new();
	private FMov32Coalescing() : base(ARM64.FMov32) { }
}

public sealed class FMov64Coalescing : MoveCoalescing
{
	public static readonly FMov64Coalescing Instance = new();
	private FMov64Coalescing() : base(ARM64.FMov64) { }
}

public abstract class RedundantMovePair : BaseTransform
{
	private protected RedundantMovePair(BaseInstruction instruction)
		: base(instruction, TransformType.Manual | TransformType.Optimization)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		if (!transform.AreCPURegistersAllocated)
			return false;

		if (!context.Result.IsPhysicalRegister || !context.Operand1.IsPhysicalRegister)
			return false;

		if (context.Result.Primitive != context.Operand1.Primitive)
			return false;

		var previous = context.Node.PreviousNonEmpty;
		if (previous == null || previous.IsBlockStartInstruction || previous.Instruction != context.Instruction)
			return false;

		if (!previous.Result.IsPhysicalRegister || !previous.Operand1.IsPhysicalRegister)
			return false;

		if (previous.Result.Primitive != previous.Operand1.Primitive
			|| previous.Result.Primitive != context.Result.Primitive)
			return false;

		return context.Result.Register == previous.Result.Register
			&& context.Operand1.Register == previous.Operand1.Register;
	}

	public override void Transform(Context context, Transform transform)
	{
		context.SetNop();
	}
}

public sealed class Mov32RedundantPair : RedundantMovePair
{
	public static readonly Mov32RedundantPair Instance = new();
	private Mov32RedundantPair() : base(ARM64.Mov32) { }
}

public sealed class Mov64RedundantPair : RedundantMovePair
{
	public static readonly Mov64RedundantPair Instance = new();
	private Mov64RedundantPair() : base(ARM64.Mov64) { }
}

public sealed class FMov32RedundantPair : RedundantMovePair
{
	public static readonly FMov32RedundantPair Instance = new();
	private FMov32RedundantPair() : base(ARM64.FMov32) { }
}

public sealed class FMov64RedundantPair : RedundantMovePair
{
	public static readonly FMov64RedundantPair Instance = new();
	private FMov64RedundantPair() : base(ARM64.FMov64) { }
}
