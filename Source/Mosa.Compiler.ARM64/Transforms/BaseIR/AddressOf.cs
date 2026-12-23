// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class AddressOf : BaseIRTransform
{
	public static readonly AddressOf Instance = new();

	private AddressOf() : base(IR.AddressOf, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var operand = context.Operand1;
		if (operand.IsStaticField || operand.IsLabel)
		{
			var address = MoveConstantToRegister(transform, context, operand);
			context.SetInstruction(ARM64.Mov64, context.Result, address);
			return;
		}

		if (!operand.IsOnStack)
			throw new Common.Exceptions.CompilerException($"ARM64 AddressOf requires a stack or static operand: {context}");

		var offset = MoveStackOffsetToRegister(transform, context, operand);
		context.SetInstruction(ARM64.AddExtended64, context.Result, transform.StackFrame, offset);
		context.Node.RetainStackSlot(operand);
	}
}
