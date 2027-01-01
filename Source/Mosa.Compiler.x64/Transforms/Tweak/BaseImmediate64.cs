// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.Tweak;

public abstract class BaseImmediate64 : BaseTransform
{
	protected BaseImmediate64(BaseInstruction instruction) : base(instruction, TransformType.Manual | TransformType.Transform)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		return context.Operand2.IsConstant && !IsConstantInSigned32BitRange(context.Operand2);
	}

	public override void Transform(Context context, Transform transform)
	{
		var value = context.Operand2;
		var register = transform.VirtualRegisters.Allocate64();
		context.InsertBefore().SetInstruction(X64.Mov64, register, value);
		context.Operand2 = register;
	}
}
