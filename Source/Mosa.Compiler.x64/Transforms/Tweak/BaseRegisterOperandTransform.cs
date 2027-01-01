// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.Tweak;

public abstract class BaseRegisterOperandTransform : BaseTransform
{
	private readonly BaseInstruction moveInstruction;
	private readonly bool hasSecondOperand;

	protected BaseRegisterOperandTransform(BaseInstruction instruction, BaseInstruction moveInstruction, bool hasSecondOperand)
		: base(instruction, TransformType.Manual | TransformType.Transform)
	{
		this.moveInstruction = moveInstruction;
		this.hasSecondOperand = hasSecondOperand;
	}

	public override bool Match(Context context, Transform transform)
	{
		return context.Operand1.IsConstant || (hasSecondOperand && context.Operand2.IsConstant);
	}

	public override void Transform(Context context, Transform transform)
	{
		if (context.Operand1.IsConstant)
			transform.MoveOperand1ToVirtualRegister(context, moveInstruction);
		else
			transform.MoveOperand2ToVirtualRegister(context, moveInstruction);
	}
}
