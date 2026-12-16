// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32;

public sealed class BranchRegister : ARM32Instruction
{
	public static readonly BranchRegister Instance = new();

	private BranchRegister() : base(0, 1) { }

	public override bool IsFlowNext => false;

	public override void Emit(Node node, OpcodeEncoder opcodeEncoder)
	{
		if (!node.Operand1.IsPhysicalRegister)
			throw new Mosa.Compiler.Common.Exceptions.CompilerException($"Invalid Opcode: {node}");

		opcodeEncoder.Append4Bits(GetConditionCode(node.ConditionCode));
		opcodeEncoder.Append24Bits(0x12FFF1);
		opcodeEncoder.Append4Bits(node.Operand1.Register.RegisterCode);
	}
}
