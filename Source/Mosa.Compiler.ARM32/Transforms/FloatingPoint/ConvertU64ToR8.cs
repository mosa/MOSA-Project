// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.FloatingPoint;

public sealed class ConvertU64ToR8 : BaseTransform
{
	public static readonly ConvertU64ToR8 Instance = new();

	private ConvertU64ToR8() : base(IR.ConvertU64ToR8, TransformType.Manual | TransformType.Transform)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		return true;
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var operand = context.Operand1;
		var low = transform.VirtualRegisters.Allocate32();
		var high = transform.VirtualRegisters.Allocate32();
		var lowR8 = transform.VirtualRegisters.AllocateR8();
		var highR8 = transform.VirtualRegisters.AllocateR8();
		var scale = transform.VirtualRegisters.AllocateR8();
		var scaledHigh = transform.VirtualRegisters.AllocateR8();
		var scaledHighTwice = transform.VirtualRegisters.AllocateR8();

		context.SetInstruction(IR.GetLow32, low, operand);
		context.AppendInstruction(IR.GetHigh32, high, operand);
		context.AppendInstruction(IR.ConvertU32ToR8, lowR8, low);
		context.AppendInstruction(IR.ConvertU32ToR8, highR8, high);
		// Build 2^32 from integers to avoid potentially unaligned floating-point constants.
		context.AppendInstruction(IR.ConvertU32ToR8, scale, Operand.CreateConstant32(65536));
		context.AppendInstruction(IR.MulR8, scaledHigh, highR8, scale);
		context.AppendInstruction(IR.MulR8, scaledHighTwice, scaledHigh, scale);
		context.AppendInstruction(IR.AddR8, result, scaledHighTwice, lowR8);
	}
}
