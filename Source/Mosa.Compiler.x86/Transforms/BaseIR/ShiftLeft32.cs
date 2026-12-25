// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Transforms.BaseIR;

/// <summary>
/// ShiftLeft32
/// </summary>
public sealed class ShiftLeft32 : BaseIRTransform
{
	public static readonly ShiftLeft32 Instance = new();

	private ShiftLeft32() : base(IR.ShiftLeft32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		context.ReplaceInstruction(context.Operand2.IsConstant || !CpuFeatures.Contains(transform.Compiler.CpuFeatures, CpuFeature.Bmi2) ? X86.Shl32 : X86.Shlx32);
	}
}
