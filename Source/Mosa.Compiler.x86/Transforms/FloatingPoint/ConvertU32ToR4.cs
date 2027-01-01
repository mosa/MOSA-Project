// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.x86.Transforms.BaseIR;

namespace Mosa.Compiler.x86.Transforms.FloatingPoint;

/// <summary>
/// ConvertR8ToU32
/// </summary>
public sealed class ConvertU32ToR4 : BaseIRTransform
{
	public static readonly ConvertU32ToR4 Instance = new();

	private ConvertU32ToR4() : base(IR.ConvertU32ToR4, TransformType.Manual | TransformType.Transform, true)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var operand = context.Operand1;

		var upper16 = transform.VirtualRegisters.Allocate32();
		var lower16 = transform.VirtualRegisters.Allocate32();
		var upper16R4 = transform.VirtualRegisters.AllocateR4();
		var lower16R4 = transform.VirtualRegisters.AllocateR4();
		var scaledUpper16R4 = transform.VirtualRegisters.AllocateR4();

		context.SetInstruction(IR.ShiftRight32, upper16, operand, Operand.CreateConstant(16));
		context.AppendInstruction(IR.And32, lower16, operand, Operand.CreateConstant(65535));
		context.AppendInstruction(IR.ConvertI32ToR4, upper16R4, upper16);
		context.AppendInstruction(IR.ConvertI32ToR4, lower16R4, lower16);
		context.AppendInstruction(IR.MulR4, scaledUpper16R4, upper16R4, Operand.CreateConstant(65536.0f));
		context.AppendInstruction(IR.AddR4, result, scaledUpper16R4, lower16R4);
	}
}
