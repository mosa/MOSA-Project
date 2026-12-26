// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Runtime;
using Mosa.Runtime.Metadata;
using Mosa.Runtime.Plug;

namespace Mosa.Kernel.BareMetal.x64;

internal static class ExceptionDiagnostics
{
	[Plug("Mosa.Runtime.Internal::ReportUnhandledException")]
	public static void Report(Pointer exceptionObject, uint depth, Pointer stackFrame, ulong cr0, ulong cr2, ulong cr3, ulong cr4)
	{
		Debug.WriteFailureContext("Unhandled managed exception");
		Debug.WriteLineM1("E", "kernel", "failure.exception", "object", exceptionObject, "depth", depth);
		Debug.WriteLineM1HexPair("E", "kernel", "failure.control", "cr0", cr0, "cr2", cr2);
		Debug.WriteLineM1HexPair("E", "kernel", "failure.paging", "cr3", cr3, "cr4", cr4);
		Debug.WriteLineM1("E", "kernel", "failure.frame", "address", stackFrame);

		var type = new TypeDefinition(Runtime.Internal.GetTypeDefinition(exceptionObject));
		Debug.WriteLineM1("E", "kernel", "failure.exception_type", "name", type.Name);
		var exception = Intrinsic.GetObjectFromAddress(exceptionObject) as Exception;
		if (exception != null)
			Debug.WriteLineM1("E", "kernel", "failure.exception_message", "message", exception.Message);

		ReportStack(stackFrame, depth);
		Debug.Fatal();
	}

	private static void ReportStack(Pointer frame, uint depth)
	{
		Debug.WriteLineM1("E", "kernel", "failure.stack.begin");
		var thread = BareMetal.Scheduler.GetFailureThread();
		var limit = Math.Min(depth, 64u);
		for (var index = 0u; index < limit && !frame.IsNull; index++)
		{
			var address = frame.ToUInt64();
			if (thread == null || address < thread.StackBottom.ToUInt64() ||
				address > ulong.MaxValue - (ulong)(Pointer.Size * 2) || address + (ulong)(Pointer.Size * 2) > thread.StackTop.ToUInt64())
			{
				Debug.WriteLineM1Hex("E", "kernel", "failure.stack.out_of_bounds", "frame", address);
				break;
			}

			var returnAddress = Internal.GetReturnAddressFromStackFrame(frame);
			Debug.WriteLineM1("E", "kernel", "failure.stack.address", "index", index, "address", returnAddress);
			if (returnAddress.IsNull)
				break;
			var method = Internal.GetMethodDefinitionViaMethodExceptionLookup(returnAddress);
			if (!method.IsNull)
				Debug.WriteLineM1("E", "kernel", "failure.stack.method", "name", method.Name);
			var previous = Internal.GetPreviousStackFrame(frame);
			if (!previous.IsNull && previous.ToUInt64() <= address)
			{
				Debug.WriteLineM1Hex("E", "kernel", "failure.stack.nonprogressing", "frame", previous.ToUInt64());
				break;
			}
			frame = previous;
		}
		Debug.WriteLineM1("E", "kernel", "failure.stack.end");
	}
}
