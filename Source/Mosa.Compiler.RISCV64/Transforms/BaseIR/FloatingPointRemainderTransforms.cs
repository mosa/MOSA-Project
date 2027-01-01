// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.RISCV64.Transforms.BaseIR;

public sealed class FloatingPointRemainderTransform : BaseTransform
{
	private readonly string methodName;

	public FloatingPointRemainderTransform(BaseInstruction source, string methodName) : base(source, TransformType.Manual | TransformType.Transform) =>
		this.methodName = methodName;

	public override bool Match(Context context, Transform transform) => true;

	public override void Transform(Context context, Transform transform) =>
		transform.ReplaceWithCall(context, "Mosa.Runtime.Math.FloatingPointRemainder", methodName);
}
