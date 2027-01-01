// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Intrinsic;

internal static partial class IntrinsicMethods
{
	private static void RoundFallback(Context context, Transform transform, Operand result, Operand input, bool wide, int direction, bool append)
	{
		var inputRegister = wide ? transform.VirtualRegisters.AllocateR8() : transform.VirtualRegisters.AllocateR4();
		var move = wide ? IR.MoveR8 : IR.MoveR4;

		if (append)
			context.AppendInstruction(move, inputRegister, input);
		else
			context.SetInstruction(move, inputRegister, input);

		var low = transform.VirtualRegisters.Allocate32();
		context.AppendInstruction(X86.Movdi32ss, low, inputRegister);
		var bits = transform.VirtualRegisters.Allocate64();
		if (wide)
		{
			var shuffled = transform.VirtualRegisters.AllocateR8();
			var high = transform.VirtualRegisters.Allocate32();
			context.AppendInstruction(ScalarBitInstructions.Shuffle, shuffled, inputRegister, Operand.CreateConstant32(0x55));
			context.AppendInstruction(X86.Movdi32ss, high, shuffled);
			context.AppendInstruction(IR.To64, bits, low, high);
		}
		else
		{
			context.AppendInstruction(IR.ZeroExtend32x64, bits, low);
		}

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
		var sign = Emit(IR.And64, bits, Constant(signMask));
		var magnitude = Emit(IR.And64, bits, Constant(signMask - 1));
		var exponent = Emit(IR.And64, Shift(magnitude, mantissa), Constant(exponentMask));
		var negative = Shift(sign, signPosition);
		var away = direction < 0 ? negative : direction > 0 ? Emit(IR.Xor64, negative, Operand.Constant64_1) : Operand.Constant64_0;

		var mxcsrSlot = transform.LocalStack.Allocate32();
		var mxcsrAddress = transform.VirtualRegisters.Allocate32();
		var mxcsr32 = transform.VirtualRegisters.Allocate32();
		var mxcsr = transform.VirtualRegisters.Allocate64();
		context.AppendInstruction(IR.AddressOf, mxcsrAddress, mxcsrSlot);
		context.AppendInstruction(ScalarBitInstructions.ReadMxcsr, null, mxcsrAddress);
		context.AppendInstruction(X86.MovLoad32, mxcsr32, mxcsrAddress, Operand.Constant32_0);
		context.AppendInstruction(IR.ZeroExtend32x64, mxcsr, mxcsr32);
		var daz = Compare(ConditionCode.NotEqual, Emit(IR.And64, mxcsr, Constant(1ul << 6)), Operand.Constant64_0);
		var subnormal = Compare(ConditionCode.Equal, exponent, Operand.Constant64_0);
		var flush = Mask(Emit(IR.And64, daz, subnormal));
		magnitude = Emit(IR.And64, magnitude, Emit(IR.Xor64, flush, Constant(ulong.MaxValue)));

		var tiny = Mask(Compare(ConditionCode.UnsignedLess, exponent, Constant(bias)));
		var large = Mask(Compare(ConditionCode.UnsignedGreaterOrEqual, exponent, Constant(bias + (ulong)mantissa)));
		var middle = Emit(IR.Xor64, Emit(IR.Or64, tiny, large), Constant(ulong.MaxValue));
		var count = Emit(IR.Sub64, Constant(bias + (ulong)mantissa), exponent);
		var unit = Emit(IR.ShiftLeft64, Operand.Constant64_1, count);
		var lowMask = Emit(IR.Sub64, unit, Operand.Constant64_1);
		var fractional = Compare(ConditionCode.NotEqual, Emit(IR.And64, bits, lowMask), Operand.Constant64_0);
		var rounded = Emit(IR.And64, bits, Emit(IR.Xor64, lowMask, Constant(ulong.MaxValue)));
		var increment = Emit(IR.And64, unit, Mask(Emit(IR.And64, fractional, away)));
		rounded = Emit(IR.Add64, rounded, increment);

		var nonzero = Compare(ConditionCode.NotEqual, magnitude, Operand.Constant64_0);
		var tinyIncrement = Emit(IR.And64, Constant(bias << mantissa), Mask(Emit(IR.And64, nonzero, away)));
		var tinyResult = Emit(IR.Or64, sign, tinyIncrement);
		var nan = Emit(IR.And64, Compare(ConditionCode.Equal, exponent, Constant(exponentMask)), Compare(ConditionCode.NotEqual, Emit(IR.And64, bits, Constant(fractionMask)), Operand.Constant64_0));
		var quiet = Emit(IR.And64, Constant(1ul << (mantissa - 1)), Mask(nan));
		var largeResult = Emit(IR.Or64, bits, quiet);
		var selected = Emit(IR.Or64, Emit(IR.And64, rounded, middle), Emit(IR.And64, tinyResult, tiny));
		selected = Emit(IR.Or64, selected, Emit(IR.And64, largeResult, large));

		var precision = Emit(IR.Or64, Emit(IR.And64, Mask(nonzero), tiny), Emit(IR.And64, Mask(fractional), middle));
		var signaling = Emit(IR.And64, nan, Compare(ConditionCode.Equal, Emit(IR.And64, bits, Constant(1ul << (mantissa - 1))), Operand.Constant64_0));
		// Converting 0, 1.5 or NaN reproduces ROUND's exact, precision or invalid exception under the current masks.
		var probeBits = Emit(IR.Or64, Emit(IR.And64, precision, Constant(0x3FC00000)), Emit(IR.And64, Mask(signaling), Constant(0x7FC00000)));
		var probe32 = transform.VirtualRegisters.Allocate32();
		var probe = transform.VirtualRegisters.AllocateR4();
		var ignored = transform.VirtualRegisters.Allocate32();
		context.AppendInstruction(IR.GetLow32, probe32, probeBits);
		context.AppendInstruction(X86.Movdssi32, probe, probe32);
		context.AppendInstruction(ScalarBitInstructions.RaiseRoundExceptions, ignored, probe);

		var resultLow = transform.VirtualRegisters.Allocate32();
		context.AppendInstruction(IR.GetLow32, resultLow, selected);
		if (wide)
		{
			var resultHigh = transform.VirtualRegisters.Allocate32();
			var lowRegister = transform.VirtualRegisters.AllocateR8();
			var highRegister = transform.VirtualRegisters.AllocateR8();
			context.AppendInstruction(IR.GetHigh32, resultHigh, selected);
			context.AppendInstruction(X86.Movdssi32, lowRegister, resultLow);
			context.AppendInstruction(X86.Movdssi32, highRegister, resultHigh);
			context.AppendInstruction(ScalarBitInstructions.Unpack, lowRegister, lowRegister, highRegister);
			context.AppendInstruction(X86.Movsd, result, lowRegister);
		}
		else
		{
			context.AppendInstruction(X86.Movdssi32, result, resultLow);
		}
	}
}
