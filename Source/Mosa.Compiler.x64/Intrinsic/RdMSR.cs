// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

/// <summary>
/// Intrinsic Methods
/// </summary>
internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::RdMSR")]
	private static void RdMSR(Context context, Transform transform)
	{
		var result = context.Result;
		var operand1 = context.Operand1;

		var rax = transform.PhysicalRegisters.Allocate64(CPURegister.RAX);
		var rdx = transform.PhysicalRegisters.Allocate64(CPURegister.RDX);
		var rcx = transform.PhysicalRegisters.Allocate64(CPURegister.RCX);

		context.SetInstruction(X64.Mov64, rcx, operand1);
		context.AppendInstruction2(X64.RdMSR, rax, rdx, rcx);
		context.AppendInstruction(X64.Shl64, rdx, rdx, Operand.CreateConstant32(32));
		context.AppendInstruction(X64.Or64, result, rax, rdx);
	}
}
