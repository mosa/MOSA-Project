// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM32.Instructions;
using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.BaseIR;

/// <summary>
/// ArithShiftRight64
/// </summary>
public sealed class ArithShiftRight64 : BaseIRTransform
{
	public static readonly ArithShiftRight64 Instance = new();

	private ArithShiftRight64() : base(IR.ArithShiftRight64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		if (context.Operand2.IsResolvedConstant)
		{
			var result = context.Result;
			var value = context.Operand1;
			var shift = context.Operand2.ConstantUnsigned32 & 63;

			if (shift == 0)
			{
				context.SetInstruction(IR.Move64, result, value);
				return;
			}

			var high = transform.VirtualRegisters.Allocate32();
			var resultHigh = transform.VirtualRegisters.Allocate32();

			context.SetInstruction(IR.GetHigh32, high, value);

			if (shift < 32)
			{
				var low = transform.VirtualRegisters.Allocate32();
				var shiftedLow = transform.VirtualRegisters.Allocate32();
				var resultLow = transform.VirtualRegisters.Allocate32();

				context.AppendInstruction(IR.GetLow32, low, value);
				context.AppendInstruction(IR.ShiftRight32, shiftedLow, low, Operand.CreateConstant32(shift));
				context.AppendInstruction(
					OrrShiftedRegisterImmediate.Instance,
					resultLow,
					shiftedLow,
					high,
					Operand.CreateConstant32(32 - shift));
				context.AppendInstruction(IR.ArithShiftRight32, resultHigh, high, Operand.CreateConstant32(shift));
				context.AppendInstruction(IR.To64, result, resultLow, resultHigh);
			}
			else
			{
				var resultLow = high;

				if (shift > 32)
				{
					resultLow = transform.VirtualRegisters.Allocate32();
					context.AppendInstruction(IR.ArithShiftRight32, resultLow, high, Operand.CreateConstant32(shift - 32));
				}

				context.AppendInstruction(IR.ArithShiftRight32, resultHigh, high, Operand.Constant32_31);
				context.AppendInstruction(IR.To64, result, resultLow, resultHigh);
			}

			return;
		}

		if (context.Operand2.IsInt64)
		{
			var amount = transform.VirtualRegisters.Allocate32();
			context.InsertBefore().SetInstruction(IR.Truncate64x32, amount, context.Operand2);
			context.Operand2 = amount;
		}

		transform.ReplaceWithCall(context, "Mosa.Runtime.ARM32.Math.Integer", "ShiftRight");
	}
}
