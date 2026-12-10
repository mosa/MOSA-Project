// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::CmpXChgLoad32")]
	private static void CmpXChgLoad32(Context context, Transform transform)
	{
		var location = context.Operand1;
		var value = context.Operand2;
		var comparand = context.Operand3;
		var result = context.Result;

		var eax = transform.PhysicalRegisters.Allocate32(CPURegister.RAX);
		var v1 = transform.VirtualRegisters.Allocate32();

		context.SetInstruction(X64.Mov32, eax, comparand);
		context.AppendInstruction(X64.Mov32, v1, value);
		context.AppendInstruction(X64.CmpXChgLoad32, eax, eax, location, Operand.Constant32_0, v1);
		context.AppendInstruction(X64.Mov32, result, eax);
	}
}
