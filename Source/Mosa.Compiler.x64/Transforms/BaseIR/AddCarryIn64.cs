// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.BaseIR;

/// <summary>
/// AddCarryIn64
/// </summary>
public sealed class AddCarryIn64 : BaseIRTransform
{
	public static readonly AddCarryIn64 Instance = new();

	private AddCarryIn64() : base(IR.AddCarryIn64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var operand1 = context.Operand1;
		var operand2 = context.Operand2;
		var operand3 = context.Operand3;

		var v1 = transform.VirtualRegisters.Allocate64();

		context.SetInstruction(X64.Add64, v1, operand1, operand2);
		context.AppendInstruction(X64.Add64, result, v1, operand3);
	}
}
