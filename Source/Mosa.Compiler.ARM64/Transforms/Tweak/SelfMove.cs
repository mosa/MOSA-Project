// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.Tweak;

public abstract class SelfMove : BaseTransform
{
	private protected SelfMove(BaseInstruction instruction)
		: base(instruction, TransformType.Manual | TransformType.Transform)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		return context.Result.IsPhysicalRegister
			&& context.Operand1.IsPhysicalRegister
			&& context.Result.Primitive == context.Operand1.Primitive
			&& context.Result.Register == context.Operand1.Register
			&& context.Result.Register != CPURegister.SP;
	}

	public override void Transform(Context context, Transform transform)
	{
		context.Empty();
	}
}

public sealed class Mov32SelfMove : SelfMove
{
	public static readonly Mov32SelfMove Instance = new();
	private Mov32SelfMove() : base(ARM64.Mov32) { }
}

public sealed class Mov64SelfMove : SelfMove
{
	public static readonly Mov64SelfMove Instance = new();
	private Mov64SelfMove() : base(ARM64.Mov64) { }
}

public sealed class FMov32SelfMove : SelfMove
{
	public static readonly FMov32SelfMove Instance = new();
	private FMov32SelfMove() : base(ARM64.FMov32) { }
}

public sealed class FMov64SelfMove : SelfMove
{
	public static readonly FMov64SelfMove Instance = new();
	private FMov64SelfMove() : base(ARM64.FMov64) { }
}
