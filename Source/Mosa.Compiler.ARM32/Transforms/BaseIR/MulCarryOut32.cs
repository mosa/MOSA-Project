// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.BaseIR;

/// <summary>
/// MulCarryOut32
/// </summary>
public sealed class MulCarryOut32 : BaseIRTransform
{
	public static readonly MulCarryOut32 Instance = new();

	private MulCarryOut32() : base(IR.MulCarryOut32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var carry = context.Result2;
		var operand1 = MoveConstantToRegister(transform, context, context.Operand1);
		var operand2 = MoveConstantToRegister(transform, context, context.Operand2);
		var high = transform.VirtualRegisters.Allocate32();

		context.SetInstruction2(ARM32.UMull, high, result, operand1, operand2);
		context.AppendInstruction(ARM32.Cmp, null, high, Operand.Constant32_0);
		context.AppendInstruction(ARM32.Mov, ConditionCode.NotEqual, carry, Operand.Constant32_1);
		context.AppendInstruction(ARM32.Mov, ConditionCode.Equal, carry, Operand.Constant32_0);
	}
}
