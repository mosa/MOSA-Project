// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal sealed class InterruptReturn64Instruction : X64Instruction
{
	internal InterruptReturn64Instruction() : base(0, 0)
	{
	}

	public override bool IsFlowNext => false;
	public override bool IsReturn => true;
	public override bool HasUnspecifiedSideEffect => true;

	public override void Emit(Node node, OpcodeEncoder opcodeEncoder)
	{
		System.Diagnostics.Debug.Assert(node.ResultCount == 0 && node.OperandCount == 0);
		opcodeEncoder.Append8Bits(0x48);
		opcodeEncoder.Append8Bits(0xCF);
	}
}
