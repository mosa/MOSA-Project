// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Transforms.BaseIR;

/// <summary>
/// ConvertI64ToR8
/// </summary>
public sealed class ConvertI64ToR8 : BaseIRTransform
{
	public static readonly ConvertI64ToR8 Instance = new();

	private ConvertI64ToR8() : base(IR.ConvertI64ToR8, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		transform.SplitOperand(context.Operand1, out var op1Low, out _);

		// FIXME: This is not correct. The low part of the 64-bit integer is being converted to double,
		// which will not yield the correct result for values larger than 2^53. A proper conversion would
		// require handling both the high and low parts of the 64-bit integer.

		context.SetInstruction(X86.Cvtsi2sd32, context.Result, op1Low);
	}
}
