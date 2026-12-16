// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.BaseIR;

/// <summary>
/// MulOverflowOut32
/// </summary>
public sealed class MulOverflowOut32 : BaseIRTransform
{
	public static readonly MulOverflowOut32 Instance = new();

	private MulOverflowOut32() : base(IR.MulOverflowOut32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var overflow = context.Result2;
		var operand1 = MoveConstantToRegister(transform, context, context.Operand1);
		var operand2 = MoveConstantToRegister(transform, context, context.Operand2);
		var high = transform.VirtualRegisters.Allocate32();
		var sign = transform.VirtualRegisters.Allocate32();

		context.SetInstruction2(ARM32.SMull, high, result, operand1, operand2);
		context.AppendInstruction(ARM32.Asr, sign, result, Operand.Constant32_31);
		context.AppendInstruction(ARM32.Cmp, null, high, sign);
		context.AppendInstruction(ARM32.Mov, ConditionCode.NotEqual, overflow, Operand.Constant32_1);
		context.AppendInstruction(ARM32.Mov, ConditionCode.Equal, overflow, Operand.Constant32_0);
	}
}
