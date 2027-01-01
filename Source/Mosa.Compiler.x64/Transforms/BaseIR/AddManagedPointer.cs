// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.BaseIR;

/// <summary>
/// AddManagedPointer
/// </summary>
public sealed class AddManagedPointer : BaseIRTransform
{
	public static readonly AddManagedPointer Instance = new();

	private AddManagedPointer() : base(IR.AddManagedPointer, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		context.ReplaceInstruction(X64.Add64);
	}
}
