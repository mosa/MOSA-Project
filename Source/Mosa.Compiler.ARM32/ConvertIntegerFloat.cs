// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32;

public sealed class ConvertIntegerFloat : ARM32Instruction
{
	public static readonly ConvertIntegerFloat Signed = new(true);
	public static readonly ConvertIntegerFloat Unsigned = new(false);

	private readonly bool signed;

	private ConvertIntegerFloat(bool signed) : base(1, 1)
	{
		this.signed = signed;
	}

	public override void Emit(Node node, OpcodeEncoder opcodeEncoder)
	{
		if (!node.Result.IsFloatingPointRegister || !node.Operand1.IsFloatingPointRegister)
			throw new Mosa.Compiler.Common.Exceptions.CompilerException($"Invalid Opcode: {node}");

		opcodeEncoder.Append4Bits(GetConditionCode(node.ConditionCode));
		opcodeEncoder.Append8Bits(0xEB);
		opcodeEncoder.Append4Bits(0x8);
		opcodeEncoder.Append4Bits(node.Result.Register.RegisterCode);
		opcodeEncoder.Append4Bits(node.Result.IsR4 ? 0xAu : 0xBu);
		opcodeEncoder.Append4Bits(signed ? 0xCu : 0x4u);
		opcodeEncoder.Append4Bits(node.Operand1.Register.RegisterCode);
	}
}
