// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32;

internal sealed class Armv6BarrierInstruction(uint opcode) : ARM32Instruction(0, 0)
{
	public static readonly Armv6BarrierInstruction Dmb = new(0x0E070FBA);
	public static readonly Armv6BarrierInstruction Dsb = new(0x0E070F9A);
	public static readonly Armv6BarrierInstruction Isb = new(0x0E070F95);

	public override bool HasUnspecifiedSideEffect => true;

	public override void Emit(Node node, OpcodeEncoder encoder)
	{
		encoder.Append32Bits(((uint)GetConditionCode(node.ConditionCode) << 28) | opcode);
	}
}
