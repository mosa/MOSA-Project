// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class MulHu32 : BaseIRTransform
{
	public static readonly MulHu32 Instance = new();
	private MulHu32() : base(IR.MulHu32, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var left = MoveConstantToRegister(transform, context, context.Operand1);
		var right = MoveConstantToRegister(transform, context, context.Operand2);
		var product = transform.VirtualRegisters.Allocate64();
		var high = transform.VirtualRegisters.Allocate64();

		context.SetInstruction(ARM64.Umull32, product, left, right);
		context.AppendInstruction(ARM64.Lsr64, high, product, Operand.CreateConstant32(32));
		context.AppendInstruction(ARM64.Mov32, result, high);
	}
}
