// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Diagnostics.CodeAnalysis;
using Mosa.Runtime.Plug;
using Mosa.Runtime.RISCV64;

namespace Mosa.Plug.Korlib.System.RISCV64;

public static class EnvironmentPlug
{
	[Plug("System.Environment::FailFast")]
	[DoesNotReturn]
	public static void FailFast(string message)
	{
		// The minimal runtime does not yet provide kernel diagnostics or string
		// output. Trap explicitly and never return to the faulting context.
		Native.FatalBreak();
		while (true)
			Native.Nop();
	}
}
