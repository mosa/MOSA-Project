// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.x86.Transforms.BaseIR;

namespace Mosa.Compiler.x86.Transforms.FloatingPoint;

public sealed class ConvertI64ToR8 : BaseIRTransform
{
	public static readonly ConvertI64ToR8 Instance = new();

	private ConvertI64ToR8() : base(IR.ConvertI64ToR8, TransformType.Manual | TransformType.Optimization)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var operand = context.Operand1;

		var low32 = transform.VirtualRegisters.Allocate32();
		var high32 = transform.VirtualRegisters.Allocate32();

		var lowR8 = transform.VirtualRegisters.AllocateR8();
		var highR8 = transform.VirtualRegisters.AllocateR8();
		var scaledHigh = transform.VirtualRegisters.AllocateR8();

		context.SetInstruction(IR.GetLow32, low32, operand);
		context.AppendInstruction(IR.GetHigh32, high32, operand);

		context.AppendInstruction(IR.ConvertU32ToR8, lowR8, low32);
		context.AppendInstruction(IR.ConvertI32ToR8, highR8, high32);

		context.AppendInstruction(IR.MulR8, scaledHigh, highR8, Operand.CreateConstant(4294967296.0));

		context.AppendInstruction(IR.AddR8, result, scaledHigh, lowR8);
	}
}
