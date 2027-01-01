// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class CallDirect : BaseIRTransform
{
	public static readonly CallDirect Instance = new();

	private CallDirect() : base(IR.CallDirect, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var target = context.Operand1;
		if (target.IsPhysicalRegister || target.IsVirtualRegister || target.IsResolvedConstant)
		{
			target = MoveConstantToRegister(transform, context, target);
			context.SetInstruction(ARM64.Blr, null, target);
			return;
		}

		context.SetInstruction(ARM64.Bl, null, target);
	}
}
