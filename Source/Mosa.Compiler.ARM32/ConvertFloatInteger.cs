// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32;

public sealed class ConvertFloatInteger : ARM32Instruction
{
	public static readonly ConvertFloatInteger ToSigned = new(true);
	public static readonly ConvertFloatInteger ToUnsigned = new(false);

	private readonly bool signed;

	private ConvertFloatInteger(bool signed) : base(1, 1)
	{
		this.signed = signed;
	}

	public override void Emit(Node node, OpcodeEncoder opcodeEncoder)
	{
		if (!node.Result.IsFloatingPointRegister || !node.Operand1.IsFloatingPointRegister)
			throw new Mosa.Compiler.Common.Exceptions.CompilerException($"Invalid Opcode: {node}");

		opcodeEncoder.Append4Bits(GetConditionCode(node.ConditionCode));
		opcodeEncoder.Append8Bits(0xEB);
		opcodeEncoder.Append4Bits(signed ? 0xDu : 0xCu);
		opcodeEncoder.Append4Bits(node.Result.Register.RegisterCode);
		opcodeEncoder.Append4Bits(node.Operand1.IsR4 ? 0xAu : 0xBu);
		opcodeEncoder.Append4Bits(0xC);
		opcodeEncoder.Append4Bits(node.Operand1.Register.RegisterCode);
	}
}
