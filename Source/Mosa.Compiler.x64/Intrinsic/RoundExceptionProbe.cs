// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal sealed class RoundExceptionProbe : X64Instruction
{
	public static readonly RoundExceptionProbe Instance = new();

	private RoundExceptionProbe() : base(1, 1)
	{
	}

	public override bool HasUnspecifiedSideEffect => true;

	public override void Emit(Node node, OpcodeEncoder encoder)
	{
		if (!node.Result.IsPhysicalRegister || !node.Operand1.IsPhysicalRegister)
			throw new Mosa.Compiler.Common.Exceptions.CompilerException($"Invalid Opcode: {node}");

		encoder.Append8Bits(0xF3);
		encoder.SuppressByte(0x40);
		encoder.Append5Bits(0b01000);
		encoder.Append1Bit(node.Result.Register.RegisterCode >> 3);
		encoder.Append1Bit(0b0);
		encoder.Append1Bit(node.Operand1.Register.RegisterCode >> 3);
		encoder.Append16Bits(0x0F2C);
		encoder.Append2Bits(0b11);
		encoder.Append3Bits(node.Result.Register.RegisterCode);
		encoder.Append3Bits(node.Operand1.Register.RegisterCode);
	}
}
