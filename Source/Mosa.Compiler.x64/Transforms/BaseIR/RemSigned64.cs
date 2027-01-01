// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.BaseIR;

/// <summary>
/// RemSigned64
/// </summary>
public sealed class RemSigned64 : BaseIRTransform
{
	public static readonly RemSigned64 Instance = new();

	private RemSigned64() : base(IR.RemSigned64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var operand1 = context.Operand1;
		var operand2 = context.Operand2;

		var v1 = transform.VirtualRegisters.Allocate64();
		var v2 = transform.VirtualRegisters.Allocate64();

		context.SetInstruction(X64.Cdq64, v1, operand1);
		context.AppendInstruction2(X64.IDiv64, v2, result, operand1, v1, operand2);
	}
}
