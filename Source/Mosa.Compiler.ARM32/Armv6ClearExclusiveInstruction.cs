// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32;

internal sealed class Armv6ClearExclusiveInstruction : ARM32Instruction
{
	public static readonly Armv6ClearExclusiveInstruction Instance = new();

	private Armv6ClearExclusiveInstruction() : base(0, 0)
	{
	}

	public override bool HasUnspecifiedSideEffect => true;

	public override void Emit(Node node, OpcodeEncoder encoder)
	{
		// STREX may succeed when the monitor does not compare addresses, so use a private scratch slot.
		encoder.Append32Bits(0xE92D0003);
		encoder.Append32Bits(0xE24DD008);
		encoder.Append32Bits(0xE18D0F91);
		encoder.Append32Bits(0xE28DD008);
		encoder.Append32Bits(0xE8BD0003);
	}
}
