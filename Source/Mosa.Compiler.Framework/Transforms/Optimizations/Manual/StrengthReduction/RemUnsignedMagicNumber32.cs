// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.Optimizations.Manual.StrengthReduction;

public sealed class RemUnsignedMagicNumber32 : BaseTransform
{
	public static readonly RemUnsignedMagicNumber32 Instance = new();

	private RemUnsignedMagicNumber32() : base(IR.RemUnsigned32, TransformType.Manual | TransformType.Optimization, 100)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		return IsResolvedConstant(context.Operand2) && !IsResolvedConstant(context.Operand1)
			&& context.Operand2.ConstantUnsigned32 > 2 && !IsPowerOfTwo32(context.Operand2)
			&& MagicQuotientRecognition.FindUnsigned(context, transform, false) != null;
	}

	public override void Transform(Context context, Transform transform)
	{
		var dividend = context.Operand1;
		var divisor = context.Operand2;
		var result = context.Result;
		var quotient = MagicQuotientRecognition.FindUnsigned(context, transform, false);
		var product = transform.VirtualRegisters.Allocate32();

		context.SetInstruction(IR.MulUnsigned32, product, quotient, divisor);
		context.AppendInstruction(IR.Sub32, result, dividend, product);
	}
}
