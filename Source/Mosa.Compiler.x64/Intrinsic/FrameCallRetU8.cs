// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

/// <summary>
/// Intrinsic Methods
/// </summary>
internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::FrameCallRetU8")]
	private static void FrameCallRetU8(Context context, Transform transform)
	{
		var result = context.Result;
		var methodAddress = context.Operand1;

		var rax = transform.PhysicalRegisters.Allocate64(CPURegister.RAX);

		context.SetInstruction(X64.Call, null, methodAddress);
		context.AppendInstruction(IR.Gen, rax);
		context.AppendInstruction(X64.Mov64, result, rax);
	}
}
