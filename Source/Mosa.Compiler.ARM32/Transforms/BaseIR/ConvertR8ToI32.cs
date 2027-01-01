// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.BaseIR;

/// <summary>
/// ConvertR8ToI32
/// </summary>
public sealed class ConvertR8ToI32 : BaseIRTransform
{
	public static readonly ConvertR8ToI32 Instance = new();

	private ConvertR8ToI32() : base(IR.ConvertR8ToI32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var operand = MoveConstantToFloatRegister(transform, context, context.Operand1);
		var converted = transform.VirtualRegisters.AllocateR4();
		context.SetInstruction(ConvertFloatInteger.ToSigned, converted, operand);
		context.AppendInstruction(ARM32.VMov2S, result, converted);
	}
}
