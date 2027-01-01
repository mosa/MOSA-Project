// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.BaseIR;

/// <summary>
/// ShiftRight64
/// </summary>
public sealed class ShiftRight64 : BaseIRTransform
{
	public static readonly ShiftRight64 Instance = new();

	private ShiftRight64() : base(IR.ShiftRight64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		context.ReplaceInstruction(context.Operand2.IsConstant || !CpuFeatures.Contains(transform.Compiler.CpuFeatures, CpuFeature.Bmi2) ? X64.Shr64 : X64.Shrx64);
	}
}
