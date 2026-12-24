// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class ConvertI32ToR4 : BaseIRTransform
{
	public static readonly ConvertI32ToR4 Instance = new();
	private ConvertI32ToR4() : base(IR.ConvertI32ToR4, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.SCvtF32To32, context.Result, operand);
	}
}

public sealed class ConvertI32ToR8 : BaseIRTransform
{
	public static readonly ConvertI32ToR8 Instance = new();
	private ConvertI32ToR8() : base(IR.ConvertI32ToR8, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.SCvtF32To64, context.Result, operand);
	}
}

public sealed class ConvertR4ToI32 : BaseIRTransform
{
	public static readonly ConvertR4ToI32 Instance = new();
	private ConvertR4ToI32() : base(IR.ConvertR4ToI32, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToFloatRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.FCvtZS32To32, context.Result, operand);
	}
}

public sealed class ConvertR8ToI32 : BaseIRTransform
{
	public static readonly ConvertR8ToI32 Instance = new();
	private ConvertR8ToI32() : base(IR.ConvertR8ToI32, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToFloatRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.FCvtZS64To32, context.Result, operand);
	}
}

public sealed class ConvertR4ToR8 : BaseIRTransform
{
	public static readonly ConvertR4ToR8 Instance = new();
	private ConvertR4ToR8() : base(IR.ConvertR4ToR8, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToFloatRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.FCvt32To64, context.Result, operand);
	}
}

public sealed class ConvertR8ToR4 : BaseIRTransform
{
	public static readonly ConvertR8ToR4 Instance = new();
	private ConvertR8ToR4() : base(IR.ConvertR8ToR4, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToFloatRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.FCvt64To32, context.Result, operand);
	}
}
