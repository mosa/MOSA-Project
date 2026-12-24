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
		var stackFrame = Runtime.Internal.GetStackFrame(1);
		var exceptionType = new TypeDefinition(Runtime.Internal.GetTypeDefinition(exceptionObject));

		for (var depth = 0u; ; depth++)
		{
			var returnAddress = Runtime.Internal.GetReturnAddressFromStackFrame(stackFrame);
			if (returnAddress.IsNull)
			{
				Runtime.Internal.Fault(0xBAD00002, depth);
				System.Environment.FailFast("Unhandled exception: no matching handler found.");
			}

			var method = Runtime.Internal.GetMethodDefinitionViaMethodExceptionLookup(returnAddress);
			if (!method.IsNull)
			{
				var region = Runtime.Internal.GetProtectedRegionEntryByAddress(returnAddress - 1, exceptionType, method);
				if (!region.IsNull)
				{
					var frame = Runtime.Internal.GetPreviousStackFrame(stackFrame);
					var stack = frame - (method.StackSize & 0xFFFF);
					Native.FrameJump(method.Method + region.HandlerOffset, stack, frame, exceptionObject);
				}
			}

			stackFrame = Runtime.Internal.GetPreviousStackFrame(stackFrame);
		}
	}
}
