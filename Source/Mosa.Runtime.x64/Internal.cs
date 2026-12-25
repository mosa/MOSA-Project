// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Runtime.Metadata;

namespace Mosa.Runtime.x64;

public static unsafe class Internal
{
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static void ExceptionHandler()
	{
		// capture this register immediately
		var exceptionObject = Intrinsic.GetExceptionRegister();

		var stackFrame = Runtime.Internal.GetStackFrame(1);
		var initialStackFrame = stackFrame;

		for (var i = 0u; ; i++)
		{
			var returnAddress = Runtime.Internal.GetReturnAddressFromStackFrame(stackFrame);

			if (returnAddress.IsNull)
			{
				Runtime.Internal.ReportUnhandledException(exceptionObject, i, initialStackFrame, Native.GetCR0(), Native.GetCR2(), Native.GetCR3(), Native.GetCR4());
				Runtime.Internal.Fault(0XBAD00002, i);
			}

			var exceptionType = new TypeDefinition(Runtime.Internal.GetTypeDefinition(exceptionObject));

			var methodDef = Runtime.Internal.GetMethodDefinitionViaMethodExceptionLookup(returnAddress);

			if (!methodDef.IsNull)
			{
				var protectedRegion = Runtime.Internal.GetProtectedRegionEntryByAddress(returnAddress - 1, exceptionType, methodDef);

				if (!protectedRegion.IsNull)
				{
					// found handler for current method, call it

					var methodStart = methodDef.Method;
					uint handlerOffset = protectedRegion.HandlerOffset;
					var jumpTarget = methodStart + handlerOffset;

					uint stackSize = methodDef.StackSize & 0xFFFF; // lower 16-bits only
					var previousFrame = Mosa.Runtime.Internal.GetPreviousStackFrame(stackFrame);
					var newStack = previousFrame - stackSize;

					Native.FrameJump(jumpTarget, newStack, previousFrame, exceptionObject);
				}
			}

			// no handler in method, go up the stack
			stackFrame = Mosa.Runtime.Internal.GetPreviousStackFrame(stackFrame);
		}
	}
}
