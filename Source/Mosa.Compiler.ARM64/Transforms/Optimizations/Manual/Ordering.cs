// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.Optimizations.Manual;

public abstract class CommutativeOrdering : BaseTransform
{
	private protected CommutativeOrdering(BaseInstruction instruction)
		: base(instruction, TransformType.Manual | TransformType.Optimization, 10)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		if (transform.AreCPURegistersAllocated)
			return false;

		if (!context.Operand1.IsVirtualRegister || !context.Operand2.IsVirtualRegister)
			return false;

		if (context.Operand1.Primitive != context.Operand2.Primitive)
			return false;

		if (context.Result == context.Operand1)
			return false;

		return UseCount(context.Operand1) > UseCount(context.Operand2);
	}

	public override void Transform(Context context, Transform transform)
	{
		(context.Operand1, context.Operand2) = (context.Operand2, context.Operand1);
	}
}

public sealed class Add32Ordering : CommutativeOrdering
{
	public static readonly Add32Ordering Instance = new();
	private Add32Ordering() : base(ARM64.Add32) { }
}

public sealed class Add64Ordering : CommutativeOrdering
{
	public static readonly Add64Ordering Instance = new();
	private Add64Ordering() : base(ARM64.Add64) { }
}

public sealed class Mul32Ordering : CommutativeOrdering
{
	public static readonly Mul32Ordering Instance = new();
	private Mul32Ordering() : base(ARM64.Mul32) { }
}

public sealed class Mul64Ordering : CommutativeOrdering
{
	public static readonly Mul64Ordering Instance = new();
	private Mul64Ordering() : base(ARM64.Mul64) { }
}

public sealed class And32Ordering : CommutativeOrdering
{
	public static readonly And32Ordering Instance = new();
	private And32Ordering() : base(ARM64.And32) { }
}

public sealed class And64Ordering : CommutativeOrdering
{
	public static readonly And64Ordering Instance = new();
	private And64Ordering() : base(ARM64.And64) { }
}

public sealed class Or32Ordering : CommutativeOrdering
{
	public static readonly Or32Ordering Instance = new();
	private Or32Ordering() : base(ARM64.Orr32) { }
}

public sealed class Or64Ordering : CommutativeOrdering
{
	public static readonly Or64Ordering Instance = new();
	private Or64Ordering() : base(ARM64.Orr64) { }
}

public sealed class Xor32Ordering : CommutativeOrdering
{
	public static readonly Xor32Ordering Instance = new();
	private Xor32Ordering() : base(ARM64.Eor32) { }
}

public sealed class Xor64Ordering : CommutativeOrdering
{
	public static readonly Xor64Ordering Instance = new();
	private Xor64Ordering() : base(ARM64.Eor64) { }
}
