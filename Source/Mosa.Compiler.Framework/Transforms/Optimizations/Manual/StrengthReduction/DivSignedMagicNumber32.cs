// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common;

namespace Mosa.Compiler.Framework.Transforms.Optimizations.Manual.StrengthReduction;

/// <summary>
/// DivSignedMagicNumber32
/// </summary>
public sealed class DivSignedMagicNumber32 : BaseTransform
{
	public static readonly DivSignedMagicNumber32 Instance = new();

	private DivSignedMagicNumber32() : base(IR.DivSigned32, TransformType.Manual | TransformType.Optimization, true)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		if (!IsResolvedConstant(context.Operand2))
			return false;

		if (IsResolvedConstant(context.Operand1))
			return false;

		var divisor = context.Operand2.ConstantSigned32;

		if (divisor == int.MinValue || (divisor >= -2 && divisor <= 2))
			return false;

		if (IsPowerOfTwo32(context.Operand2))
			return false;

		return true;
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var dividend = context.Operand1;
		var divisor = context.Operand2.ConstantSigned32;
		var (magic, shift) = DivisionTwiddling.GetMagicNumber(divisor);
		var signedMagic = unchecked((int)magic);
		var registers = transform.VirtualRegisters;
		var high = registers.Allocate32();
		var sign = registers.Allocate32();
		var correction = registers.Allocate32();
		var signedHigh = registers.Allocate32();

		// Convert the unsigned high product to the signed high product.
		context.SetInstruction(IR.MulHu32, high, dividend, Operand.CreateConstant32(magic));
		context.AppendInstruction(IR.ArithShiftRight32, sign, dividend, Operand.Constant32_31);
		context.AppendInstruction(IR.And32, correction, sign, Operand.CreateConstant32(magic));
		context.AppendInstruction(IR.Sub32, signedHigh, high, correction);

		if (signedMagic < 0)
		{
			var adjustedHigh = registers.Allocate32();
			context.AppendInstruction(IR.Sub32, adjustedHigh, signedHigh, dividend);
			signedHigh = adjustedHigh;
		}

		if ((divisor > 0 && signedMagic < 0) || (divisor < 0 && signedMagic > 0))
		{
			var adjusted = registers.Allocate32();
			context.AppendInstruction(divisor > 0 ? IR.Add32 : IR.Sub32, adjusted, signedHigh, dividend);
			signedHigh = adjusted;
		}

		if (shift > 0)
		{
			var shifted = registers.Allocate32();
			context.AppendInstruction(IR.ArithShiftRight32, shifted, signedHigh, Operand.CreateConstant32(shift));
			signedHigh = shifted;
		}

		var rounding = registers.Allocate32();
		context.AppendInstruction(IR.ShiftRight32, rounding, signedHigh, Operand.Constant32_31);
		context.AppendInstruction(IR.Add32, result, signedHigh, rounding);
	}
}
