// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.Optimizations.Manual.StrengthReduction;

public sealed class RemUnsignedMagicNumber64 : BaseTransform
{
	public static readonly RemUnsignedMagicNumber64 Instance = new();

	private RemUnsignedMagicNumber64() : base(IR.RemUnsigned64, TransformType.Manual | TransformType.Optimization, 100)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		return IsResolvedConstant(context.Operand2)
			&& !IsResolvedConstant(context.Operand1)
			&& context.Operand2.ConstantUnsigned64 > 2
			&& !IsPowerOfTwo64(context.Operand2)
			&& (MagicQuotientRecognition.FindUnsigned(context, transform, true) != null
				|| (transform.Is32BitPlatform && transform.Architecture.SupportsUnsignedMultiplyHigh64));
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var dividend = context.Operand1;
		var divisor = context.Operand2;
		var quotient = MagicQuotientRecognition.FindUnsigned(context, transform, true);
		var product = transform.VirtualRegisters.Allocate64();

		if (quotient == null)
		{
			quotient = transform.VirtualRegisters.Allocate64();
			context.SetInstruction(IR.DivUnsigned64, quotient, dividend, divisor);
			context.AppendInstruction(IR.MulUnsigned64, product, quotient, divisor);
		}
		else
		{
			context.SetInstruction(IR.MulUnsigned64, product, quotient, divisor);
		}

		context.AppendInstruction(IR.Sub64, result, dividend, product);
	}
}
