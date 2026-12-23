// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

internal static class StackAddress
{
	public static bool TryTransform(Transform transform, Context context)
	{
		var operand1 = context.Operand1;
		var operand2 = context.Operand2;
		var baseOperand = IsFrameBase(transform, operand1) ? operand1 : IsFrameBase(transform, operand2) ? operand2 : null;
		if (baseOperand == null)
			return false;

		var offset = ReferenceEquals(baseOperand, operand1) ? operand2 : operand1;
		if (!offset.IsOnStack)
			return false;

		var stackSlot = offset;
		offset = BaseARM32Transform.MoveStackOffsetToRegister(transform, context, offset);
		context.SetInstruction(ARM64.AddExtended64, context.Result, baseOperand, offset);
		context.Node.RetainStackSlot(stackSlot);
		return true;
	}

	private static bool IsFrameBase(Transform transform, Operand operand)
	{
		return ReferenceEquals(operand, transform.StackFrame) || ReferenceEquals(operand, transform.StackPointer);
	}
}
