// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class Add64 : BaseIRTransform
{
	public static readonly Add64 Instance = new();

	private Add64() : base(IR.Add64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		if (StackAddress.TryTransform(transform, context))
			return;

		if (context.Operand2.IsPhysicalRegister && context.Operand2.Register == CPURegister.SP)
		{
			var operand1 = context.Operand1;
			context.Operand1 = context.Operand2;
			context.Operand2 = operand1;
		}
		else
		{
			MoveConstantRight(transform, context);
		}

		Translate(transform, context, ARM64.Add64, true);
	}
}
