// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.RuntimeCall;

/// <summary>
/// ConvertR4ToR8
/// </summary>
public sealed class ConvertR4ToR8 : BaseARM32Transform
{
	public static readonly ConvertR4ToR8 Instance = new();

	private ConvertR4ToR8() : base(IR.ConvertR4ToR8, TransformType.Manual | TransformType.Transform)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		return true;
	}

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToFloatRegister(transform, context, context.Operand1);
		context.SetInstruction(ConvertFloatPrecision.Instance, context.Result, operand);
	}
}
