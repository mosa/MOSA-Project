// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.x64.Transforms.BaseIR;

namespace Mosa.Compiler.x64.Transforms.FloatingPoint;

/// <summary>
/// ConvertU32ToR8
/// </summary>
public sealed class ConvertU32ToR8 : BaseIRTransform
{
	public static readonly ConvertU32ToR8 Instance = new();

	private ConvertU32ToR8() : base(IR.ConvertU32ToR8, TransformType.Manual | TransformType.Transform, true)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var operand = context.Operand1;

		var upper31 = transform.VirtualRegisters.Allocate32();
		var lowBit = transform.VirtualRegisters.Allocate32();
		var upper31R8 = transform.VirtualRegisters.AllocateR8();
		var doubledUpper31 = transform.VirtualRegisters.AllocateR8();
		var lowBitR8 = transform.VirtualRegisters.AllocateR8();

		context.SetInstruction(IR.ShiftRight32, upper31, operand, Operand.CreateConstant(1));
		context.AppendInstruction(IR.And32, lowBit, operand, Operand.CreateConstant(1));
		context.AppendInstruction(IR.ConvertI32ToR8, upper31R8, upper31);
		context.AppendInstruction(IR.MulR8, doubledUpper31, upper31R8, Operand.CreateConstant(2.0));
		context.AppendInstruction(IR.ConvertI32ToR8, lowBitR8, lowBit);
		context.AppendInstruction(IR.AddR8, result, doubledUpper31, lowBitR8);
	}
}
