// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.Tweak;

public sealed class MovStore64 : BaseTransform
{
	public static readonly MovStore64 Instance = new();

	private MovStore64() : base(X64.MovStore64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		return context.Operand3.IsResolvedConstant
			&& context.Operand3.ConstantSigned64 is < int.MinValue or > int.MaxValue;
	}

	public override void Transform(Context context, Transform transform)
	{
		// MOV r/m64, imm32 sign-extends its immediate; larger values need a register.
		var value = context.Operand3;
		var register = transform.VirtualRegisters.Allocate64();
		context.InsertBefore().SetInstruction(X64.Mov64, register, value);
		context.Operand3 = register;
	}
}
