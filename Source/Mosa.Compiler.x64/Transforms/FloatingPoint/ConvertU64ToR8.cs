// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.x64.Transforms.BaseIR;

namespace Mosa.Compiler.x64.Transforms.FloatingPoint;

public sealed class ConvertU64ToR8 : BaseIRTransform
{
	public static readonly ConvertU64ToR8 Instance = new();

	private ConvertU64ToR8() : base(IR.ConvertU64ToR8, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var operand = context.Operand1;

		var low32 = transform.VirtualRegisters.Allocate32();
		var high64 = transform.VirtualRegisters.Allocate64();
		var high32 = transform.VirtualRegisters.Allocate32();
		var lowR8 = transform.VirtualRegisters.AllocateR8();
		var highR8 = transform.VirtualRegisters.AllocateR8();
		var scaledHigh = transform.VirtualRegisters.AllocateR8();

		context.SetInstruction(IR.Truncate64x32, low32, operand);
		context.AppendInstruction(IR.ShiftRight64, high64, operand, Operand.CreateConstant(32));
		context.AppendInstruction(IR.Truncate64x32, high32, high64);
		context.AppendInstruction(IR.ConvertU32ToR8, lowR8, low32);
		context.AppendInstruction(IR.ConvertU32ToR8, highR8, high32);
		context.AppendInstruction(IR.MulR8, scaledHigh, highR8, Operand.CreateConstant(4294967296.0));
		context.AppendInstruction(IR.AddR8, result, scaledHigh, lowR8);
	}
}
