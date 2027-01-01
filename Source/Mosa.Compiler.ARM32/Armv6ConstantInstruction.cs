// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32;

internal sealed class Armv6ConstantInstruction : ARM32Instruction
{
	public static readonly Armv6ConstantInstruction Low = new(false);
	public static readonly Armv6ConstantInstruction High = new(true);

	private readonly bool high;

	private Armv6ConstantInstruction(bool high) : base(1, high ? (byte)2 : (byte)1)
	{
		this.high = high;
	}

	public override void Emit(Node node, OpcodeEncoder encoder)
	{
		var register = node.Result.Register.RegisterCode;
		var operand = high ? node.Operand2 : node.Operand1;
		var condition = (uint)GetConditionCode(node.ConditionCode) << 28;

		if (operand.IsUnresolvedConstant)
		{
			if (high || (!operand.IsLabel && !operand.IsStaticField))
				throw new CompilerException($"Unsupported ARMv6 symbolic constant: {node}");

			encoder.Append32Bits(condition | 0x059F0000u | (register << 12));
			encoder.Append32Bits(0xEA000000);
			encoder.AppendNBitImmediate(operand, 32, 0);
			return;
		}

		var value = operand.ConstantUnsigned32;
		if (operand.IsOnStack)
			value = high ? value >> 16 : value & 0xFFFF;

		if (value > 0xFFFF)
			throw new CompilerException($"Invalid ARM constant halfword: {node}");

		if (high)
		{
			EmitImmediate(encoder, condition, 0x03C00000, register, register, 0xFF000000);
			EmitImmediate(encoder, condition, 0x03C00000, register, register, 0x00FF0000);
			if ((value & 0xFF) != 0)
				EmitImmediate(encoder, condition, 0x03800000, register, register, (value & 0xFF) << 16);
			if ((value & 0xFF00) != 0)
				EmitImmediate(encoder, condition, 0x03800000, register, register, (value & 0xFF00) << 16);
		}
		else
		{
			EmitImmediate(encoder, condition, 0x03A00000, register, 0, value & 0xFF);
			if ((value & 0xFF00) != 0)
				EmitImmediate(encoder, condition, 0x03800000, register, register, value & 0xFF00);
		}
	}

	private static void EmitImmediate(OpcodeEncoder encoder, uint condition, uint opcode, uint destination, uint source, uint value)
	{
		if (!ARMHelper.CalculateRotatedImmediateValue(value, out var immediate, out _, out _))
			throw new CompilerException($"Invalid ARMv6 immediate: {value:X8}");

		encoder.Append32Bits(condition | opcode | (source << 16) | (destination << 12) | immediate);
	}
}
