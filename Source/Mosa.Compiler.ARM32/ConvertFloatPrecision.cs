// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32;

public sealed class ConvertFloatPrecision : ARM32Instruction
{
	public static readonly ConvertFloatPrecision Instance = new();

	private ConvertFloatPrecision() : base(1, 1)
	{
	}

	public override void Emit(Node node, OpcodeEncoder opcodeEncoder)
	{
		if (!node.Result.IsFloatingPointRegister || !node.Operand1.IsFloatingPointRegister || node.Result.IsR4 == node.Operand1.IsR4)
			throw new Mosa.Compiler.Common.Exceptions.CompilerException($"Invalid Opcode: {node}");

		opcodeEncoder.Append4Bits(GetConditionCode(node.ConditionCode));
		opcodeEncoder.Append8Bits(0xEB);
		opcodeEncoder.Append4Bits(0x7);
		opcodeEncoder.Append4Bits(node.Result.Register.RegisterCode);
		opcodeEncoder.Append4Bits(node.Operand1.IsR4 ? 0xAu : 0xBu);
		opcodeEncoder.Append4Bits(0xC);
		opcodeEncoder.Append4Bits(node.Operand1.Register.RegisterCode);
	}
}
