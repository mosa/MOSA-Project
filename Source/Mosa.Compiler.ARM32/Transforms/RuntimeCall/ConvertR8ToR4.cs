// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.RuntimeCall;

/// <summary>
/// ConvertR8ToR4
/// </summary>
public sealed class ConvertR8ToR4 : BaseARM32Transform
{
	public static readonly ConvertR8ToR4 Instance = new();

	private ConvertR8ToR4() : base(IR.ConvertR8ToR4, TransformType.Manual | TransformType.Transform)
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
