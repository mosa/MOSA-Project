// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.InteropServices;

namespace Mosa.Runtime.x86;

/// <summary>
/// Saves and restores the local processor's maskable interrupt state.
/// </summary>
/// <remarks>
/// This does not prevent exceptions, non-maskable interrupts, explicit scheduling, or execution on other processors.
/// The caller must not migrate or yield between saving and restoring the state.
/// </remarks>
#pragma warning disable CA1060 // Compiler intrinsics, not operating-system P/Invoke.
[NoSafePoint]
[NoManagedAllocation]
public static class InterruptState
{
	private const uint InterruptFlag = 0x200;

	/// <summary>
	/// Disables maskable interrupts and returns the previous processor flags.
	/// </summary>
	[DllImport("Mosa.Compiler.x86.Intrinsic::SaveAndDisableInterrupts")]
	public static extern uint SaveAndDisable();

	/// <summary>
	/// Restores the interrupt-enable state saved on this processor. Calls must be paired in nesting order.
	/// </summary>
	public static void Restore(uint flags)
	{
		if ((flags & InterruptFlag) != 0)
			Native.Sti();
		else
			Native.Cli();
	}
}
