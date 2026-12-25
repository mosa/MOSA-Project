// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.BaseIR;

/// <summary>
/// ShiftLeft64
/// </summary>
public sealed class ShiftLeft64 : BaseIRTransform
{
	public static readonly ShiftLeft64 Instance = new();

	private ShiftLeft64() : base(IR.ShiftLeft64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		context.ReplaceInstruction(context.Operand2.IsConstant || !CpuFeatures.Contains(transform.Compiler.CpuFeatures, CpuFeature.Bmi2) ? X64.Shl64 : X64.Shlx64);
	}
}
