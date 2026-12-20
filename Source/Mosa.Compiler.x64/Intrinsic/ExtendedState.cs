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
}
