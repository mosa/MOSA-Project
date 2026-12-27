// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.BaseIR;

public sealed class SubCarryIn64 : BaseIRTransform
{
	public static readonly SubCarryIn64 Instance = new();

	private SubCarryIn64() : base(IR.SubCarryIn64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var operand1 = context.Operand1;
		var operand2 = context.Operand2;
		var operand3 = context.Operand3;
		var intermediate = transform.VirtualRegisters.Allocate64();

		context.SetInstruction(X64.Sub64, intermediate, operand1, operand2);
		context.AppendInstruction(X64.Sub64, result, intermediate, operand3);
	}
}
