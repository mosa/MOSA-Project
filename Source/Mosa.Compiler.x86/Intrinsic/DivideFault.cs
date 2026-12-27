// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x86.Intrinsic::DivideByZeroFault")]
	private static void DivideByZeroFault(Context context, Transform transform)
	{
		ManagedFault(context, transform, "ThrowDivideByZeroException");
	}

	[IntrinsicMethod("Mosa.Compiler.x86.Intrinsic::DivideOverflowFault")]
	private static void DivideOverflowFault(Context context, Transform transform)
	{
		ManagedFault(context, transform, "ThrowOverflowException");
	}

	[IntrinsicMethod("Mosa.Compiler.x86.Intrinsic::NullReferenceFault")]
	private static void NullReferenceFault(Context context, Transform transform)
	{
		ManagedFault(context, transform, "ThrowNullReferenceException");
	}

	private static void ManagedFault(Context context, Transform transform, string methodName)
	{
		var method = transform.Compiler.InternalRuntimeType.FindMethodByName(methodName);
		transform.MethodScanner.MethodDirectInvoked(method, transform.Method);
		var eax = transform.PhysicalRegisters.Allocate32(CPURegister.EAX);

		context.SetInstruction(X86.Push32, null, eax);
		context.AppendInstruction(X86.JmpExternal, null, Operand.CreateLabel(method, transform.Is32BitPlatform));
	}
}
