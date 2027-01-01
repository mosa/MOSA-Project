// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Transforms.BaseIR;

/// <summary>
/// ArithShiftRight32
/// </summary>
public sealed class ArithShiftRight32 : BaseIRTransform
{
	public static readonly ArithShiftRight32 Instance = new();

	private ArithShiftRight32() : base(IR.ArithShiftRight32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		context.ReplaceInstruction(context.Operand2.IsConstant || !CpuFeatures.Contains(transform.Compiler.CpuFeatures, CpuFeature.Bmi2) ? X86.Sar32 : X86.Sarx32);
	}
}
