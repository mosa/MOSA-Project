// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal sealed class StoreMxcsr : X64Instruction
{
	public static readonly StoreMxcsr Instance = new();

	private StoreMxcsr() : base(0, 1)
	{
	}

	public override bool HasUnspecifiedSideEffect => true;

	public override bool IsMemoryWrite => true;

	public override void Emit(Node node, OpcodeEncoder opcodeEncoder)
	{
		if (!node.Operand1.IsPhysicalRegister)
			throw new Mosa.Compiler.Common.Exceptions.CompilerException($"Invalid Opcode: {node}");

		opcodeEncoder.SuppressByte(0x40);
		opcodeEncoder.Append7Bits(0b0100000);
		opcodeEncoder.Append1Bit(node.Operand1.Register.RegisterCode >> 3);
		opcodeEncoder.Append24Bits(0x0FAE5C);
		opcodeEncoder.Append5Bits(0b00100);
		opcodeEncoder.Append3Bits(node.Operand1.Register.RegisterCode);
		opcodeEncoder.Append8Bits(0);
	}
}
