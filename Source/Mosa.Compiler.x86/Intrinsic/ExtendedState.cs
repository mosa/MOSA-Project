// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x86.Intrinsic::Fxsave")]
	private static void Fxsave(Context context, Transform transform)
	{
		context.SetInstruction(X86.Fxsave, null, context.Operand1);
	}

	[IntrinsicMethod("Mosa.Compiler.x86.Intrinsic::Fxrstor")]
	private static void Fxrstor(Context context, Transform transform)
	{
		context.SetInstruction(X86.Fxrstor, null, context.Operand1);
	}

	[IntrinsicMethod("Mosa.Compiler.x86.Intrinsic::XsetbvLegacy")]
	private static void XsetbvLegacy(Context context, Transform transform)
	{
		var ecx = transform.PhysicalRegisters.Allocate32(CPURegister.ECX);
		var eax = transform.PhysicalRegisters.Allocate32(CPURegister.EAX);
		var edx = transform.PhysicalRegisters.Allocate32(CPURegister.EDX);

		context.SetInstruction(X86.Mov32, ecx, Operand.Constant32_0);
		context.AppendInstruction(X86.Mov32, eax, Operand.CreateConstant32(3));
		context.AppendInstruction(X86.Mov32, edx, Operand.Constant32_0);
		context.AppendInstruction(X86.Xsetbv, null, ecx, eax, edx);
	}
}
