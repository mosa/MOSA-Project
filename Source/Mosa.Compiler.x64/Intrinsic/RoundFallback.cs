// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	private static void RoundFallback(Context context, Transform transform, Operand result, Operand input, bool wide, int direction, bool append)
	{
		var inputRegister = wide ? transform.VirtualRegisters.AllocateR8() : transform.VirtualRegisters.AllocateR4();
		var move = wide ? X64.Movsd : X64.Movss;

		if (append)
			context.AppendInstruction(move, inputRegister, input);
		else
			context.SetInstruction(move, inputRegister, input);

		var bits = transform.VirtualRegisters.Allocate64();
		context.AppendInstruction(X64.Movdi64sd, bits, inputRegister);

		var slot = transform.LocalStack.Allocate32();
		var address = transform.VirtualRegisters.Allocate64();
		var mxcsr32 = transform.VirtualRegisters.Allocate32();
		var mxcsr = transform.VirtualRegisters.Allocate64();
		context.AppendInstruction(IR.AddressOf, address, slot);
		context.AppendInstruction(StoreMxcsr.Instance, null, address);
		context.AppendInstruction(IR.Load32, mxcsr32, address, Operand.Constant32_0);
		context.AppendInstruction(IR.ZeroExtend32x64, mxcsr, mxcsr32);

		Operand Constant(ulong value) => Operand.CreateConstant64(value);
		Operand Emit(BaseInstruction instruction, Operand left, Operand right)
		{
			var destination = transform.VirtualRegisters.Allocate64();
			context.AppendInstruction(instruction, destination, left, right);
			return destination;
		}

		Operand Compare(ConditionCode condition, Operand left, Operand right)
		{
			var destination = transform.VirtualRegisters.Allocate64();
			context.AppendInstruction(IR.Compare64x64, condition, destination, left, right);
			return destination;
		}

		Operand Mask(Operand flag) => Emit(IR.Sub64, Operand.Constant64_0, flag);
		Operand Shift(Operand value, int amount) => Emit(IR.ShiftRight64, value, Operand.CreateConstant32((uint)amount));
		var mantissa = wide ? 52 : 23;
		var signPosition = wide ? 63 : 31;
		var bias = wide ? 1023ul : 127ul;
		var exponentMask = wide ? 0x7FFul : 0xFFul;
		var signMask = 1ul << signPosition;
		var fractionMask = (1ul << mantissa) - 1;
		var magnitudeMask = signMask - 1;
		var sign = Emit(IR.And64, bits, Constant(signMask));
		var magnitude = Emit(IR.And64, bits, Constant(magnitudeMask));
		var exponent = Emit(IR.And64, Shift(magnitude, mantissa), Constant(exponentMask));
		var negative = Shift(sign, signPosition);
		var away = direction < 0 ? negative : direction > 0 ? Emit(IR.Xor64, negative, Operand.Constant64_1) : Operand.Constant64_0;

		// Select between |x| < 1, the fractional range, and already-integral/NaN values.
		var tiny = Mask(Compare(ConditionCode.UnsignedLess, exponent, Constant(bias)));
		var large = Mask(Compare(ConditionCode.UnsignedGreaterOrEqual, exponent, Constant(bias + (ulong)mantissa)));
		var middle = Emit(IR.Xor64, Emit(IR.Or64, tiny, large), Constant(ulong.MaxValue));
		var count = Emit(IR.Sub64, Constant(bias + (ulong)mantissa), exponent);
		var unit = Emit(IR.ShiftLeft64, Operand.Constant64_1, count);
		var lowMask = Emit(IR.Sub64, unit, Operand.Constant64_1);
		var fractionalBits = Emit(IR.And64, bits, lowMask);
		var fractional = Compare(ConditionCode.NotEqual, fractionalBits, Operand.Constant64_0);
		var rounded = Emit(IR.And64, bits, Emit(IR.Xor64, lowMask, Constant(ulong.MaxValue)));
		var increment = Emit(IR.And64, unit, Mask(Emit(IR.And64, fractional, away)));
		rounded = Emit(IR.Add64, rounded, increment);

		var nonzero = Compare(ConditionCode.NotEqual, magnitude, Operand.Constant64_0);
		var denormal = Compare(ConditionCode.Equal, exponent, Operand.Constant64_0);
		var daz = Emit(IR.And64, Shift(mxcsr, 6), Operand.Constant64_1);
		var treatedAsZero = Emit(IR.And64, denormal, daz);
		nonzero = Emit(IR.And64, nonzero, Emit(IR.Xor64, treatedAsZero, Operand.Constant64_1));
		var tinyIncrement = Emit(IR.And64, Constant(bias << mantissa), Mask(Emit(IR.And64, nonzero, away)));
		var tinyResult = Emit(IR.Or64, sign, tinyIncrement);
		var nan = Emit(IR.And64, Compare(ConditionCode.Equal, exponent, Constant(exponentMask)), Compare(ConditionCode.NotEqual, Emit(IR.And64, bits, Constant(fractionMask)), Operand.Constant64_0));
		var quiet = Emit(IR.And64, Constant(1ul << (mantissa - 1)), Mask(nan));
		var largeResult = Emit(IR.Or64, bits, quiet);
		var selected = Emit(IR.Or64, Emit(IR.And64, rounded, middle), Emit(IR.And64, tinyResult, tiny));
		selected = Emit(IR.Or64, selected, Emit(IR.And64, largeResult, large));

		// CVTTSS2SI raises precision for 1.5 and invalid for a quiet NaN, respecting MXCSR masks.
		var precision = Emit(IR.Or64, Emit(IR.And64, Mask(nonzero), tiny), Emit(IR.And64, Mask(fractional), middle));
		var signaling = Emit(IR.And64, nan, Compare(ConditionCode.Equal, Emit(IR.And64, bits, Constant(1ul << (mantissa - 1))), Operand.Constant64_0));
		var probeBits = Emit(IR.Or64, Emit(IR.And64, precision, Constant(0x3FC00000)), Emit(IR.And64, Mask(signaling), Constant(0x7FC00000)));
		var probe = transform.VirtualRegisters.AllocateR4();
		var ignored = transform.VirtualRegisters.Allocate32();
		context.AppendInstruction(X64.Movdsdi64, probe, probeBits);
		context.AppendInstruction(RoundExceptionProbe.Instance, ignored, probe);
		context.AppendInstruction(X64.Movdsdi64, result, selected);
	}
}
