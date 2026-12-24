// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;
using Mosa.Runtime;
using Mosa.Runtime.ARM32;

namespace Mosa.Kernel.BareMetal.ARM32;

internal static class ARM32SecondaryProcessors
{
	private const uint VectorBaseAddress = 0x02FF0000;
	private const uint SecondaryEntryOffset = 0x200;
	private const uint AcknowledgementOffset = 0x300;
	private const uint LocalInterruptControllerAddress = 0x40000000;
	private const uint Mailbox3Set0Offset = 0x8C;
	private const uint DataCacheLineSize = 32;
	private const uint ProcessorCount = 4;
	private const uint PollLimit = 20000000;
	private const uint AcknowledgementBaseAddress = VectorBaseAddress + AcknowledgementOffset;
	private static int startedProcessorCount = 1;

	internal static int StartedProcessorCount => startedProcessorCount;

	internal static void Start()
	{
		if (!BootSettings.EnableSecondaryProcessors)
		{
			Debug.WriteLine("M1 I smp startup.disabled arch=arm32");
			return;
		}

		if (SystemBoard.BoardType is not (BoardType.RaspberryPi2 or BoardType.RaspberryPi3))
		{
			Debug.WriteLine("M1 W smp startup.unsupported arch=arm32");
			return;
		}

		var vectorBase = new Pointer(VectorBaseAddress);
		for (var core = 0u; core < ProcessorCount; core++)
			vectorBase.Store32(AcknowledgementOffset + core * sizeof(uint), 0);

		InstallEntryPoint(vectorBase);
		Debug.WriteLine("M1 D smp trampoline.installed arch=arm32");

		var entryPoint = VectorBaseAddress + SecondaryEntryOffset;
		var mailboxes = new Pointer(LocalInterruptControllerAddress + Mailbox3Set0Offset);
		for (var core = 1u; core < ProcessorCount; core++)
			mailboxes.Store32(core * 16, entryPoint);
		Debug.WriteLine("M1 D smp mailbox.sent arch=arm32");

		Native.DataSyncBarrier();
		Native.SendEvent();
		Debug.WriteLine("M1 D smp release.event.sent arch=arm32");

		var started = 1u;
		for (var attempt = 0u; attempt < PollLimit && started != ProcessorCount; attempt++)
		{
			Native.DataSyncBarrier();
			started = 1;
			for (var core = 1u; core < ProcessorCount; core++)
				if (vectorBase.Load32(AcknowledgementOffset + core * sizeof(uint)) == 1)
					started++;
			Native.Yield();
		}

		if (started != ProcessorCount)
		{
			Debug.WriteLine("M1 E smp startup.timeout arch=arm32 started=", started);
			Debug.Fatal();
		}

		startedProcessorCount = (int)started;
		Debug.WriteLine("M1 I smp processors.online arch=arm32 count=", started);
	}

	private static void InstallEntryPoint(Pointer vectorBase)
	{
		// Stackless trampoline: acknowledge the core ID, then remain in WFE.
		vectorBase.Store32(SecondaryEntryOffset, 0xEE100FB0);
		vectorBase.Store32(SecondaryEntryOffset + 4, 0xE2000003);
		vectorBase.Store32(SecondaryEntryOffset + 8, 0xE59F1018);
		vectorBase.Store32(SecondaryEntryOffset + 12, 0xE0811100);
		vectorBase.Store32(SecondaryEntryOffset + 16, 0xE3A02001);
		vectorBase.Store32(SecondaryEntryOffset + 20, 0xE5812000);
		vectorBase.Store32(SecondaryEntryOffset + 24, 0xF57FF04F);
		vectorBase.Store32(SecondaryEntryOffset + 28, 0xEAFFFFFF);
		vectorBase.Store32(SecondaryEntryOffset + 32, 0xE320F002);
		vectorBase.Store32(SecondaryEntryOffset + 36, 0xEAFFFFFD);
		vectorBase.Store32(SecondaryEntryOffset + 40, AcknowledgementBaseAddress);

		for (var offset = SecondaryEntryOffset; offset <= SecondaryEntryOffset + 40; offset += DataCacheLineSize)
			Native.CleanDataCacheLine(vectorBase + offset);

		Native.DataSyncBarrier();
		Native.InvalidateInstructionCache();
		Native.DataSyncBarrier();
		Native.InstructionSyncBarrier();
	}
}
