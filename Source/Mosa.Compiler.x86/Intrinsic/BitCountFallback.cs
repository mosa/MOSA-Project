// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Intrinsic;

internal static class BitCountFallback
{
	public static void Popcnt32(Context context, Transform transform)
	{
		var result = context.Result;
		var value = context.Operand1;
		var copy = transform.VirtualRegisters.Allocate32();
		context.SetInstruction(X86.Mov32, copy, value);
		AppendPopcount(context, transform, result, copy);
	}

	public static void Lzcnt32(Context context, Transform transform)
	{
		var result = context.Result;
		var value = context.Operand1;
		var current = transform.VirtualRegisters.Allocate32();
		context.SetInstruction(X86.Mov32, current, value);

		foreach (var shift in new uint[] { 1, 2, 4, 8, 16 })
		{
			var shifted = transform.VirtualRegisters.Allocate32();
			var next = transform.VirtualRegisters.Allocate32();
			context.AppendInstruction(X86.Shr32, shifted, current, Operand.CreateConstant32(shift));
			context.AppendInstruction(X86.Or32, next, current, shifted);
			current = next;
		}

		var inverted = transform.VirtualRegisters.Allocate32();
		context.AppendInstruction(X86.Not32, inverted, current);
		AppendPopcount(context, transform, result, inverted);
	}

	public static void Tzcnt32(Context context, Transform transform)
	{
		var result = context.Result;
		var value = context.Operand1;
		var copy = transform.VirtualRegisters.Allocate32();
		var decremented = transform.VirtualRegisters.Allocate32();
		var inverted = transform.VirtualRegisters.Allocate32();
		var mask = transform.VirtualRegisters.Allocate32();
		context.SetInstruction(X86.Mov32, copy, value);
		context.AppendInstruction(X86.Sub32, decremented, copy, Operand.Constant32_1);
		context.AppendInstruction(X86.Not32, inverted, copy);
		context.AppendInstruction(X86.And32, mask, inverted, decremented);
		AppendPopcount(context, transform, result, mask);
	}

	private static void AppendPopcount(Context context, Transform transform, Operand result, Operand value)
	{
		var shifted = transform.VirtualRegisters.Allocate32();
		var masked = transform.VirtualRegisters.Allocate32();
		var pairs = transform.VirtualRegisters.Allocate32();
		context.AppendInstruction(X86.Shr32, shifted, value, Operand.Constant32_1);
		context.AppendInstruction(X86.And32, masked, shifted, Operand.CreateConstant32(0x55555555));
		context.AppendInstruction(X86.Sub32, pairs, value, masked);

		var low = transform.VirtualRegisters.Allocate32();
		var highShifted = transform.VirtualRegisters.Allocate32();
		var high = transform.VirtualRegisters.Allocate32();
		var nibbles = transform.VirtualRegisters.Allocate32();
		context.AppendInstruction(X86.And32, low, pairs, Operand.CreateConstant32(0x33333333));
		context.AppendInstruction(X86.Shr32, highShifted, pairs, Operand.CreateConstant32(2));
		context.AppendInstruction(X86.And32, high, highShifted, Operand.CreateConstant32(0x33333333));
		context.AppendInstruction(X86.Add32, nibbles, low, high);

		var shiftedNibbles = transform.VirtualRegisters.Allocate32();
		var sum = transform.VirtualRegisters.Allocate32();
		var bytes = transform.VirtualRegisters.Allocate32();
		var shiftedBytes = transform.VirtualRegisters.Allocate32();
		var words = transform.VirtualRegisters.Allocate32();
		var shiftedWords = transform.VirtualRegisters.Allocate32();
		var total = transform.VirtualRegisters.Allocate32();
		context.AppendInstruction(X86.Shr32, shiftedNibbles, nibbles, Operand.CreateConstant32(4));
		context.AppendInstruction(X86.Add32, sum, nibbles, shiftedNibbles);
		context.AppendInstruction(X86.And32, bytes, sum, Operand.CreateConstant32(0x0F0F0F0F));
		context.AppendInstruction(X86.Shr32, shiftedBytes, bytes, Operand.CreateConstant32(8));
		context.AppendInstruction(X86.Add32, words, bytes, shiftedBytes);
		context.AppendInstruction(X86.Shr32, shiftedWords, words, Operand.CreateConstant32(16));
		context.AppendInstruction(X86.Add32, total, words, shiftedWords);
		context.AppendInstruction(X86.And32, result, total, Operand.CreateConstant32(63));
	}
}
