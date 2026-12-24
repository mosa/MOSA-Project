// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class MoveR4 : BaseIRTransform
{
	public static readonly MoveR4 Instance = new();
	private MoveR4() : base(IR.MoveR4, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToFloatRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.FMov32, context.Result, operand);
	}
}

public sealed class MoveR8 : BaseIRTransform
{
	public static readonly MoveR8 Instance = new();
	private MoveR8() : base(IR.MoveR8, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToFloatRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.FMov64, context.Result, operand);
	}
}

public sealed class LoadR4 : BaseIRTransform
{
	public static readonly LoadR4 Instance = new();
	private LoadR4() : base(IR.LoadR4, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
		=> TransformLoad(transform, context, ARM64.FLdr32, context.Result, context.Operand1, context.Operand2);
}

public sealed class LoadR8 : BaseIRTransform
{
	public static readonly LoadR8 Instance = new();
	private LoadR8() : base(IR.LoadR8, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
		=> TransformLoad(transform, context, ARM64.FLdr64, context.Result, context.Operand1, context.Operand2);
}

public sealed class LoadParamR4 : BaseIRTransform
{
	public static readonly LoadParamR4 Instance = new();
	private LoadParamR4() : base(IR.LoadParamR4, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
		=> TransformLoad(transform, context, ARM64.FLdr32, context.Result, transform.StackFrame, context.Operand1);
}

public sealed class LoadParamR8 : BaseIRTransform
{
	public static readonly LoadParamR8 Instance = new();
	private LoadParamR8() : base(IR.LoadParamR8, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
		=> TransformLoad(transform, context, ARM64.FLdr64, context.Result, transform.StackFrame, context.Operand1);
}

public sealed class StoreR4 : BaseIRTransform
{
	public static readonly StoreR4 Instance = new();
	private StoreR4() : base(IR.StoreR4, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
		=> TransformStore(transform, context, ARM64.FStr32, context.Operand1, context.Operand2, context.Operand3);
}

public sealed class StoreR8 : BaseIRTransform
{
	public static readonly StoreR8 Instance = new();
	private StoreR8() : base(IR.StoreR8, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
		=> TransformStore(transform, context, ARM64.FStr64, context.Operand1, context.Operand2, context.Operand3);
}

public sealed class StoreParamR4 : BaseIRTransform
{
	public static readonly StoreParamR4 Instance = new();
	private StoreParamR4() : base(IR.StoreParamR4, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
		=> TransformStore(transform, context, ARM64.FStr32, transform.StackFrame, context.Operand1, context.Operand2);
}

public sealed class StoreParamR8 : BaseIRTransform
{
	public static readonly StoreParamR8 Instance = new();
	private StoreParamR8() : base(IR.StoreParamR8, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
		=> TransformStore(transform, context, ARM64.FStr64, transform.StackFrame, context.Operand1, context.Operand2);
}
