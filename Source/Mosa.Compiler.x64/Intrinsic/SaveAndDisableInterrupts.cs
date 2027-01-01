// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	private static readonly X64Instruction SaveAndDisableInterruptsInstruction = new SaveAndDisableInterruptsInstruction();

	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::SaveAndDisableInterrupts")]
	private static void SaveAndDisableInterrupts(Context context, Transform transform)
	{
		context.SetInstruction(SaveAndDisableInterruptsInstruction, context.Result);
	}
}

internal sealed class SaveAndDisableInterruptsInstruction : X64Instruction
{
	internal SaveAndDisableInterruptsInstruction() : base(1, 0)
	{
	}

	public override bool HasUnspecifiedSideEffect => true;

	public override void Emit(Node node, OpcodeEncoder opcodeEncoder)
	{
		System.Diagnostics.Debug.Assert(node.ResultCount == 1 && node.OperandCount == 0);
		System.Diagnostics.Debug.Assert(opcodeEncoder.CheckOpcodeAlignment());

		opcodeEncoder.Append8Bits(0x9C);
		opcodeEncoder.Append8Bits(0xFA);

		var registerCode = node.Result.Register.RegisterCode;
		if (registerCode >= 8)
			opcodeEncoder.Append8Bits(0x41);

		opcodeEncoder.Append8Bits((byte)(0x58 + (registerCode & 7)));
		System.Diagnostics.Debug.Assert(opcodeEncoder.CheckOpcodeAlignment());
	}
}
