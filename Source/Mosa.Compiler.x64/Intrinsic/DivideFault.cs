// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::DivideByZeroFault")]
	private static void DivideByZeroFault(Context context, Transform transform)
	{
		DivideFault(context, transform, "ThrowDivideByZeroException");
	}

	[IntrinsicMethod("Mosa.Compiler.x64.Intrinsic::DivideOverflowFault")]
	private static void DivideOverflowFault(Context context, Transform transform)
	{
		DivideFault(context, transform, "ThrowOverflowException");
	}

	private static void DivideFault(Context context, Transform transform, string methodName)
	{
		var method = transform.Compiler.InternalRuntimeType.FindMethodByName(methodName);
		transform.MethodScanner.MethodDirectInvoked(method, transform.Method);
		var rax = transform.PhysicalRegisters.Allocate64(CPURegister.RAX);

		context.SetInstruction(X64.Push64, null, rax);
		context.AppendInstruction(X64.JmpExternal, null, Operand.CreateLabel(method, transform.Is32BitPlatform));
	}
}
