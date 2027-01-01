// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	private enum BitCountKind { Popcnt, Lzcnt, Tzcnt }

	private static void BitCountFallback(Context context, Transform transform, bool wide, BitCountKind kind)
	{
		var result = context.Result;
		var input = context.Operand1;
		Operand Allocate() => wide ? transform.VirtualRegisters.Allocate64() : transform.VirtualRegisters.Allocate32();
		Operand Constant(ulong value) => wide ? Operand.CreateConstant64(value) : Operand.CreateConstant32((uint)value);
		var move = wide ? IR.Move64 : IR.Move32;
		var shift = wide ? IR.ShiftRight64 : IR.ShiftRight32;
		var and = wide ? IR.And64 : IR.And32;
		var or = wide ? IR.Or64 : IR.Or32;
		var xor = wide ? IR.Xor64 : IR.Xor32;
		var add = wide ? IR.Add64 : IR.Add32;
		var sub = wide ? IR.Sub64 : IR.Sub32;
		var all = wide ? ulong.MaxValue : uint.MaxValue;
		var value = Allocate();
		context.SetInstruction(move, value, input);

		Operand Emit(BaseInstruction instruction, Operand left, Operand right)
		{
			var destination = Allocate();
			context.AppendInstruction(instruction, destination, left, right);
			return destination;
		}

		if (kind == BitCountKind.Lzcnt)
		{
			for (var count = 1; count < (wide ? 64 : 32); count *= 2)
				value = Emit(or, value, Emit(shift, value, Operand.CreateConstant32((uint)count)));

			value = Emit(xor, value, Constant(all));
		}
		else if (kind == BitCountKind.Tzcnt)
		{
			var previous = Emit(sub, value, Constant(1));
			var inverted = Emit(xor, value, Constant(all));
			value = Emit(and, previous, inverted);
		}

		// Accumulate population counts in progressively larger bit lanes.
		var mask1 = Constant(wide ? 0x5555555555555555ul : 0x55555555ul);
		var mask2 = Constant(wide ? 0x3333333333333333ul : 0x33333333ul);
		var mask4 = Constant(wide ? 0x0F0F0F0F0F0F0F0Ful : 0x0F0F0F0Ful);
		var pairs = Emit(and, Emit(shift, value, Operand.Constant32_1), mask1);
		value = Emit(sub, value, pairs);
		var low = Emit(and, value, mask2);
		var high = Emit(and, Emit(shift, value, Operand.CreateConstant32(2)), mask2);
		value = Emit(add, low, high);
		value = Emit(and, Emit(add, value, Emit(shift, value, Operand.CreateConstant32(4))), mask4);

		for (var count = 8; count < (wide ? 64 : 32); count *= 2)
			value = Emit(add, value, Emit(shift, value, Operand.CreateConstant32((uint)count)));

		context.AppendInstruction(and, result, value, Constant(wide ? 0x7Ful : 0x3Ful));
	}
}
