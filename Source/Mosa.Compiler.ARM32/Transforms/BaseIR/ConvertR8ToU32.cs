// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.BaseIR;

/// <summary>
/// ConvertR8ToU32
/// </summary>
public sealed class ConvertR8ToU32 : BaseIRTransform
{
	public static readonly ConvertR8ToU32 Instance = new();

	private ConvertR8ToU32() : base(IR.ConvertR8ToU32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var operand = MoveConstantToFloatRegister(transform, context, context.Operand1);
		var converted = transform.VirtualRegisters.AllocateR4();
		context.SetInstruction(ConvertFloatInteger.ToUnsigned, converted, operand);
		context.AppendInstruction(ARM32.VMov2S, result, converted);
	}
}
