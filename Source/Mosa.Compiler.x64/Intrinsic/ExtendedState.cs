// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::Fxsave")]
	private static void Fxsave(Context context, Transform transform)
	{
		var address = context.Operand1;
		var register = transform.PhysicalRegisters.Allocate64(CPURegister.RAX);

		context.SetInstruction(X64.Mov64, register, address);
		context.AppendInstruction(X64.Fxsave, null, register);
	}

	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::Fxrstor")]
	private static void Fxrstor(Context context, Transform transform)
	{
		var address = context.Operand1;
		var register = transform.PhysicalRegisters.Allocate64(CPURegister.RAX);

		context.SetInstruction(IR.KillAll);
		context.AppendInstruction(X64.Mov64, register, address);
		context.AppendInstruction(X64.Fxrstor, null, register);
	}

	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::XsetbvLegacy")]
	private static void XsetbvLegacy(Context context, Transform transform)
	{
		var ecx = transform.PhysicalRegisters.Allocate32(CPURegister.RCX);
		var eax = transform.PhysicalRegisters.Allocate32(CPURegister.RAX);
		var edx = transform.PhysicalRegisters.Allocate32(CPURegister.RDX);

		context.SetInstruction(X64.Mov32, ecx, Operand.Constant32_0);
		context.AppendInstruction(X64.Mov32, eax, Operand.CreateConstant32(3));
		context.AppendInstruction(X64.Mov32, edx, Operand.Constant32_0);
		context.AppendInstruction(X64.Xsetbv, null, ecx, eax, edx);
	}
}
