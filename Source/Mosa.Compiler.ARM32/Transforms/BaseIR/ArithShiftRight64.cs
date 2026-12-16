// Copyright (c) MOSA Project. Licensed under the New BSD License.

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
		if (context.Operand2.IsInt64)
		{
			var amount = transform.VirtualRegisters.Allocate32();
			context.InsertBefore().SetInstruction(IR.Truncate64x32, amount, context.Operand2);
			context.Operand2 = amount;
		}

		transform.ReplaceWithCall(context, "Mosa.Runtime.ARM32.Math.Integer", "ShiftRight");
	}
}
