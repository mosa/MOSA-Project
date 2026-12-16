// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.BaseIR;

/// <summary>
/// CompareR8
/// </summary>
public sealed class CompareR8 : BaseIRTransform
{
	public static readonly CompareR8 Instance = new();

	private CompareR8() : base(IR.CompareR8, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		//FloatCompare(context, X64.Ucomisd);

		var instruction = X64.Ucomisd;

		var result = context.Result;
		var condition = context.ConditionCode;
		var operand1 = context.Operand1;
		var operand2 = context.Operand2;

		operand1 = MoveConstantToFloatRegister(transform, context, operand1);
		operand2 = MoveConstantToFloatRegister(transform, context, operand2);

		var v1 = transform.VirtualRegisters.Allocate32();

		if (condition == ConditionCode.Equal)
		{
			var v2 = transform.VirtualRegisters.Allocate32();
			context.SetInstruction(instruction, null, operand1, operand2);
			context.AppendInstruction(X64.Setcc, ConditionCode.Equal, v1);
			context.AppendInstruction(X64.Setcc, ConditionCode.NoParity, v2);
			context.AppendInstruction(X64.Movzx8To32, v1, v1);
			context.AppendInstruction(X64.Movzx8To32, v2, v2);
			context.AppendInstruction(X64.And32, result, v1, v2);
			return;
		}
		else if (condition == ConditionCode.NotEqual)
		{
			var v2 = transform.VirtualRegisters.Allocate32();
			context.SetInstruction(instruction, null, operand1, operand2);
			context.AppendInstruction(X64.Setcc, ConditionCode.NotEqual, v1);
			context.AppendInstruction(X64.Setcc, ConditionCode.Parity, v2);
			context.AppendInstruction(X64.Movzx8To32, v1, v1);
			context.AppendInstruction(X64.Movzx8To32, v2, v2);
			context.AppendInstruction(X64.Or32, result, v1, v2);
			return;
		}
		else if (condition is ConditionCode.Greater or ConditionCode.UnsignedGreater)
		{
			context.SetInstruction(instruction, null, operand1, operand2);
			context.AppendInstruction(X64.Setcc, ConditionCode.UnsignedGreater, v1);
			context.AppendInstruction(X64.Movzx8To32, result, v1);
			return;
		}
		else if (condition is ConditionCode.Less or ConditionCode.UnsignedLess)
		{
			context.SetInstruction(instruction, null, operand2, operand1);
			context.AppendInstruction(X64.Setcc, ConditionCode.UnsignedGreater, v1);
			context.AppendInstruction(X64.Movzx8To32, result, v1);
			return;
		}
		else if (condition is ConditionCode.GreaterOrEqual or ConditionCode.UnsignedGreaterOrEqual)
		{
			context.SetInstruction(instruction, null, operand1, operand2);
			context.AppendInstruction(X64.Setcc, ConditionCode.NoCarry, v1);
			context.AppendInstruction(X64.Movzx8To32, result, v1);
			return;
		}
		else if (condition is ConditionCode.LessOrEqual or ConditionCode.UnsignedLessOrEqual)
		{
			context.SetInstruction(instruction, null, operand2, operand1);
			context.AppendInstruction(X64.Setcc, ConditionCode.NoCarry, v1);
			context.AppendInstruction(X64.Movzx8To32, result, v1);
			return;
		}
	}
}
