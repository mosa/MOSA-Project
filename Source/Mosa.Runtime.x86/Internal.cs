// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Runtime.Metadata;

namespace Mosa.Runtime.x86;

public static unsafe class Internal
{
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static void ExceptionHandler()
	{
		// capture this register immediately
		var exceptionObject = Intrinsic.GetExceptionRegister();
		var initialStackFrame = Runtime.Internal.GetStackFrame(1);

		Runtime.ExceptionDispatcher.Dispatch(ExceptionDispatchPlatform.Instance, exceptionObject, initialStackFrame);
	}

	public static void Anchor()
	{ }
}
