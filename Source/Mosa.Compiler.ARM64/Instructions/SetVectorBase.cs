// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Instructions;

public sealed class SetVectorBase : ARM64Instruction
{
	public SetVectorBase()
		: base(0, 1)
	{
	}

	public override bool HasUnspecifiedSideEffect => true;

	public override void Emit(Node node, OpcodeEncoder opcodeEncoder)
	{
		System.Diagnostics.Debug.Assert(node.ResultCount == 0);
		System.Diagnostics.Debug.Assert(node.OperandCount == 1);
		System.Diagnostics.Debug.Assert(opcodeEncoder.CheckOpcodeAlignment());

		if (node.Operand1.IsPhysicalRegister && node.Operand1.Register.IsInteger && node.Operand1.IsInt64 && node.Operand1.Register.RegisterCode != 31)
		{
			opcodeEncoder.Append32Bits(0xD5033F9F);
			opcodeEncoder.Append32Bits(0xD518C000 | (uint)node.Operand1.Register.RegisterCode);
			opcodeEncoder.Append32Bits(0xD5033FDF);
			System.Diagnostics.Debug.Assert(opcodeEncoder.CheckOpcodeAlignment());
			return;
		}

		throw new Common.Exceptions.CompilerException($"Invalid Opcode: {node}");
	}
}
