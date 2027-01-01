// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Runtime.Metadata;

namespace Mosa.Runtime.ARM64;

public static class Internal
{
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static void ExceptionHandler()
	{
		var exceptionObject = Intrinsic.GetExceptionRegister();
		var initialStackFrame = Runtime.Internal.GetStackFrame(1);

		Runtime.ExceptionDispatcher.Dispatch(ExceptionDispatchPlatform.Instance, exceptionObject, initialStackFrame);
	}
}
