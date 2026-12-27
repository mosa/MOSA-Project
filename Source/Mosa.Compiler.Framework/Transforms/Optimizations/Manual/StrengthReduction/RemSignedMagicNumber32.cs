// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common;

namespace Mosa.Compiler.Framework.Transforms.Optimizations.Manual.StrengthReduction;

public sealed class RemSignedMagicNumber32 : BaseTransform
{
	public static readonly RemSignedMagicNumber32 Instance = new();

	private RemSignedMagicNumber32() : base(IR.RemSigned32, TransformType.Manual | TransformType.Optimization, 100)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		if (!IsResolvedConstant(context.Operand2) || IsResolvedConstant(context.Operand1))
			return false;

		var divisor = context.Operand2.ConstantSigned32;
		if (divisor == int.MinValue || (divisor >= -2 && divisor <= 2))
			return false;

		var magnitude = divisor < 0 ? (uint)-divisor : (uint)divisor;
		return !BitTwiddling.IsPowerOfTwo(magnitude) && MagicQuotientRecognition.FindSigned32(context, transform) != null;
	}

	public override void Transform(Context context, Transform transform)
	{
		var dividend = context.Operand1;
		var divisor = context.Operand2;
		var result = context.Result;
		var quotient = MagicQuotientRecognition.FindSigned32(context, transform);
		var product = transform.VirtualRegisters.Allocate32();

		context.SetInstruction(IR.MulSigned32, product, quotient, divisor);
		context.AppendInstruction(IR.Sub32, result, dividend, product);
	}
}
