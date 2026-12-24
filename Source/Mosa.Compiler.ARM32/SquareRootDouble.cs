// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32;

public sealed class SquareRootDouble : ARM32Instruction
{
	public static readonly SquareRootDouble Instance = new();

	private SquareRootDouble() : base(1, 1)
	{
	}

	public override void Emit(Node node, OpcodeEncoder opcodeEncoder)
	{
		if (!node.Result.IsPhysicalRegister || !node.Result.IsR8 || !node.Operand1.IsPhysicalRegister || !node.Operand1.IsR8)
			throw new CompilerException($"Invalid Opcode: {node}");

		opcodeEncoder.Append4Bits(GetConditionCode(node.ConditionCode));
		opcodeEncoder.Append12Bits(0xEB1);
		opcodeEncoder.Append4Bits(node.Result.Register.RegisterCode);
		opcodeEncoder.Append8Bits(0xBC);
		opcodeEncoder.Append4Bits(node.Operand1.Register.RegisterCode);
	}
}
