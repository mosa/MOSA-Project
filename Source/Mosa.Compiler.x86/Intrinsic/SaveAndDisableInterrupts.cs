// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Intrinsic;

internal static partial class IntrinsicMethods
{
	private static readonly X86Instruction SaveAndDisableInterruptsInstruction = new SaveAndDisableInterruptsInstruction();

	[IntrinsicMethod("Mosa.Compiler.x86.Intrinsic::SaveAndDisableInterrupts")]
	private static void SaveAndDisableInterrupts(Context context, Transform transform)
	{
		context.SetInstruction(SaveAndDisableInterruptsInstruction, context.Result);
	}
}

internal sealed class SaveAndDisableInterruptsInstruction : X86Instruction
{
	internal SaveAndDisableInterruptsInstruction() : base(1, 0)
	{
	}

	public override bool HasUnspecifiedSideEffect => true;

	public override void Emit(Node node, OpcodeEncoder opcodeEncoder)
	{
		System.Diagnostics.Debug.Assert(node.ResultCount == 1 && node.OperandCount == 0);
		System.Diagnostics.Debug.Assert(opcodeEncoder.CheckOpcodeAlignment());
		opcodeEncoder.Append8Bits(0x9C); // pushfd
		opcodeEncoder.Append8Bits(0xFA); // cli
		opcodeEncoder.Append4Bits(0b0101);
		opcodeEncoder.Append1Bit(1);
		opcodeEncoder.Append3Bits(node.Result.Register.RegisterCode);
		System.Diagnostics.Debug.Assert(opcodeEncoder.CheckOpcodeAlignment());
	}
}
