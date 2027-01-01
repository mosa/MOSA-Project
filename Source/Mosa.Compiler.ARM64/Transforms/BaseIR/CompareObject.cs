// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class CompareObject : BaseIRTransform
{
	public static readonly CompareObject Instance = new();

	private CompareObject() : base(IR.CompareObject, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		Compare32x32.Compare(transform, context, ARM64.Cmp64);
	}
}
