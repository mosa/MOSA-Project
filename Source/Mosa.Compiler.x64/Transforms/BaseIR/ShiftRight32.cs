// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.BaseIR;

/// <summary>
/// ShiftRight32
/// </summary>
public sealed class ShiftRight32 : BaseIRTransform
{
	public static readonly ShiftRight32 Instance = new();

	private ShiftRight32() : base(IR.ShiftRight32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		context.ReplaceInstruction(context.Operand2.IsConstant || !CpuFeatures.Contains(transform.Compiler.CpuFeatures, CpuFeature.Bmi2) ? X64.Shr32 : X64.Shrx32);
	}
}
