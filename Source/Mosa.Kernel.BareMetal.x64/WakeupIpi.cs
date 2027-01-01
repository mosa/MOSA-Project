// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

[NoSafePoint]
internal static class WakeupIpi
{
	internal const uint Vector = InterruptVector.WakeupIpi;
	private static int[] handled;

	internal static void Initialize(int processorCount)
	{
		handled = new int[processorCount];
	}

	internal static bool Send(int processorSlot)
	{
		if (handled == null || processorSlot <= 0 || processorSlot >= handled.Length ||
			!ApStartup.TryGetApicId(processorSlot, out var apicId))
			return false;
		return LocalAPIC.TrySendFixed(ApStartup.ApicMapping, apicId, Vector);
	}

	internal static int GetHandledCount(int processorSlot)
	{
		if (handled == null || processorSlot < 0 || processorSlot >= handled.Length)
			return 0;
		return Interlocked.CompareExchange(ref handled[processorSlot], 0, 0);
	}

	internal static void HandleInterrupt()
	{
		Native.Cli();
		var slot = ApStartup.GetProcessorIndex();
		if (handled == null || slot < 0 || slot >= handled.Length)
		{
			Debug.WriteLineM1("E", "interrupt", "x64_wakeup.processor_unmapped");
			Debug.Fatal();
		}
		Interlocked.Increment(ref handled[slot]);
		ApStartup.SendEndOfInterrupt();
	}
}
