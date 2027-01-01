// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

/// <summary>
/// Intrinsic Methods
/// </summary>
internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::Invlpg")]
	private static void Invlpg(Context context, Transform transform)
	{
		var address = context.Operand1;
		var register = transform.PhysicalRegisters.Allocate64(CPURegister.RAX);

		context.SetInstruction(X64.Mov64, register, address);
		context.AppendInstruction(X64.Invlpg, null, register);
	}
}
