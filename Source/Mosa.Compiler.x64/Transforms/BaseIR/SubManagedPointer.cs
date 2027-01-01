// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.BaseIR;

/// <summary>
/// SubManagedPointer
/// </summary>
public sealed class SubManagedPointer : BaseIRTransform
{
	public static readonly SubManagedPointer Instance = new();

	private SubManagedPointer() : base(IR.SubManagedPointer, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		context.ReplaceInstruction(X64.Sub64);
	}
}
