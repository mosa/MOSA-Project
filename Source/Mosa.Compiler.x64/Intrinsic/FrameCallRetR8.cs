// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

/// <summary>
/// Intrinsic Methods
/// </summary>
internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::FrameCallRetR8")]
	private static void FrameCallRetR8(Context context, Transform transform)
	{
		var result = context.Result;
		var methodAddress = context.Operand1;

		var xmm0 = transform.PhysicalRegisters.AllocateR8(CPURegister.XMM0);

		context.SetInstruction(X64.Call, null, methodAddress);
		context.AppendInstruction(IR.Gen, xmm0);
		context.AppendInstruction(X64.Movdi64sd, result, xmm0);
	}
}
