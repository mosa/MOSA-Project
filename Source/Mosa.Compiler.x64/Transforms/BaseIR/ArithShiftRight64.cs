// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.BaseIR;

/// <summary>
/// ArithShiftRight64
/// </summary>
public sealed class ArithShiftRight64 : BaseIRTransform
{
	public static readonly ArithShiftRight64 Instance = new();

	private ArithShiftRight64() : base(IR.ArithShiftRight64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		context.ReplaceInstruction(context.Operand2.IsConstant || !CpuFeatures.Contains(transform.Compiler.CpuFeatures, CpuFeature.Bmi2) ? X64.Sar64 : X64.Sarx64);
	}
}
