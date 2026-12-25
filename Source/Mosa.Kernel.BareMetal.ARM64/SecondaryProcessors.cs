// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Threading;
using Mosa.Kernel.BareMetal;
using Mosa.Runtime;
using Mosa.Runtime.ARM64;

namespace Mosa.Kernel.BareMetal.ARM64;

public static class SecondaryProcessors
{
	private const uint SecondaryProcessorPollLimit = 20000000;
	private static Pointer framebufferResponse;
	private static Pointer debugSerial;
	private static ulong smpResponse;
	private static bool smpRequested;
	private static int startedSecondaryProcessors;
	private static int releaseSecondaryProcessors;
	private static int processorCount = 1;
	private static ulong[] processorMpidrs;
	private static int[] startedProcessorSlots;

	internal static Pointer FramebufferResponse => framebufferResponse;
	internal static int ProcessorCount => processorCount;

	public static void InitializeFramebufferResponse(ulong request)
	{
		framebufferResponse = request == 0 ? Pointer.Zero : new Pointer(request).LoadPointer(40);
	}

	public static void InitializeSmpResponse(ulong request)
	{
		debugSerial = Pointer.Zero;
		if (request != 0)
		{
			var directMap = new Pointer(request).LoadPointer(136);
			if (!directMap.IsNull)
			{
				var offset = directMap.Load64(8);
				if (offset <= ulong.MaxValue - 0x09000000UL)
					debugSerial = new Pointer(offset + 0x09000000UL);
			}
		}

		smpRequested = request != 0 && new Pointer(request).Load64(192) == 0xc7b1dd30df4c8b88UL &&
			new Pointer(request).Load64(200) == 0x0a82e883a194f07bUL &&
			new Pointer(request).Load64(208) == 0x95a67b819a1b857eUL &&
			new Pointer(request).Load64(216) == 0xa0b61b723b6a73e0UL;
		smpResponse = smpRequested ? new Pointer(request).Load64(232) : 0;
	}

	[NoSafePoint]
	internal static void DebugWrite(byte value)
	{
		if (debugSerial.IsNull)
			return;

		while ((debugSerial.Load32(0x18) & 0x20) != 0)
		{ }

		debugSerial.Store32(value);
	}

	public static void Start()
	{
		if (!BootSettings.EnableSecondaryProcessors || !smpRequested)
		{
			processorMpidrs = new[] { NormalizeMpidr(Native.MrsMpidrEl1()) };
			return;
		}

		if (smpResponse == 0)
		{
			Debug.WriteLine("M1 E smp response.missing arch=arm64");
			Debug.Fatal();
		}

		var response = new Pointer(smpResponse);
		var cpuCount = response.Load64(24);
		var cpuArray = response.Load64(32);
		var bspMpidr = NormalizeMpidr(response.Load64(16));
		if (response.Load64() != 0 || response.Load64(8) != 0 || cpuCount == 0 || cpuCount > 256 ||
			cpuArray == 0 || (cpuArray & 7) != 0 || cpuArray > ulong.MaxValue - cpuCount * 8)
		{
			Debug.WriteLine("M1 E smp response.invalid arch=arm64");
			Debug.Fatal();
		}

		var expected = (int)cpuCount - 1;
		var entry = Pointer.Zero;
		if (expected > 0)
		{
			entry = Intrinsic.GetDelegateMethodAddress(new Action(EnterSecondaryProcessor));
			if (entry.IsNull)
			{
				Debug.WriteLine("M1 E smp entry.missing arch=arm64");
				Debug.Fatal();
			}
		}

		processorMpidrs = new ulong[(int)cpuCount];
		startedProcessorSlots = new int[(int)cpuCount];
		var nextProcessorSlot = 1;
		var foundBootstrapProcessor = false;
		for (var index = 0UL; index < cpuCount; index++)
		{
			var infoAddress = new Pointer(cpuArray + index * 8).Load64();
			if (infoAddress == 0 || (infoAddress & 7) != 0 || infoAddress > ulong.MaxValue - 40)
			{
				Debug.WriteLine("M1 E smp cpu-record.invalid arch=arm64");
				Debug.Fatal();
			}

			var info = new Pointer(infoAddress);
			if (info.Load64(24) != 0)
			{
				Debug.WriteLine("M1 E smp cpu.already-released arch=arm64");
				Debug.Fatal();
			}

			var processorId = info.Load32();
			var mpidr = NormalizeMpidr(info.Load64(8));
			for (var previous = 0UL; previous < index; previous++)
			{
				var previousAddress = new Pointer(cpuArray + previous * 8).Load64();
				var previousInfo = new Pointer(previousAddress);
				if (previousInfo.Load32() == processorId || NormalizeMpidr(previousInfo.Load64(8)) == mpidr)
				{
					Debug.WriteLine("M1 E smp cpu.duplicate arch=arm64");
					Debug.Fatal();
				}
			}

			if (mpidr == bspMpidr)
			{
				if (foundBootstrapProcessor)
				{
					Debug.WriteLine("M1 E smp bsp.duplicate arch=arm64");
					Debug.Fatal();
				}
				foundBootstrapProcessor = true;
				processorMpidrs[0] = mpidr;
			}
			else
				processorMpidrs[nextProcessorSlot++] = mpidr;
		}

		if (!foundBootstrapProcessor)
		{
			Debug.WriteLine("M1 E smp bsp.invalid arch=arm64");
			Debug.Fatal();
		}

		for (var index = 0UL; index < cpuCount; index++)
		{
			var infoAddress = new Pointer(cpuArray + index * 8).Load64();
			var info = new Pointer(infoAddress);
			if (NormalizeMpidr(info.Load64(8)) == bspMpidr)
				continue;

			Native.Dmb();
			if (Native.AtomicCompareExchange64((info + 24).ToInt64(), entry.ToInt64(), 0) != 0)
			{
				Debug.WriteLine("M1 E smp cpu.release.failed arch=arm64");
				Debug.Fatal();
			}
		}
		Native.Sev();

		for (var attempt = 0u; attempt < SecondaryProcessorPollLimit &&
			Interlocked.CompareExchange(ref startedSecondaryProcessors, 0, 0) < expected; attempt++)
			Native.Yield();

		var started = Interlocked.CompareExchange(ref startedSecondaryProcessors, 0, 0);
		if (started != expected)
		{
			Debug.WriteLine("M1 E smp startup.timeout arch=arm64 started=", (ulong)started, " expected=", (ulong)expected);
			Debug.Fatal();
		}

		processorCount = expected + 1;
		Debug.WriteLine("M1 I smp processors.online arch=arm64 count=", (ulong)processorCount);
	}

	// Keep only the MPIDR affinity fields; U and MT are not processor identities.
	private static ulong NormalizeMpidr(ulong mpidr) => mpidr & 0x000000FF00FFFFFFUL;

	[NoSafePoint]
	internal static int GetProcessorIndex()
	{
		var mpidr = NormalizeMpidr(Native.MrsMpidrEl1());
		for (var index = 0; index < processorMpidrs.Length; index++)
			if (processorMpidrs[index] == mpidr)
				return index;

		Debug.WriteLine("M1 E smp cpu.unknown arch=arm64 mpidr=0x", new Hex8(mpidr));
		Debug.Fatal();
		return -1;
	}

	[NoSafePoint]
	internal static void EnableManagedSecondaryProcessors()
	{
		if (processorCount < 2)
			return;

		Interlocked.Exchange(ref releaseSecondaryProcessors, 1);
		for (var attempt = 0u; BareMetal.Scheduler.StartedProcessorCount != processorCount; attempt++)
		{
			if (attempt >= SecondaryProcessorPollLimit)
			{
				Debug.WriteLine("M1 E smp scheduler.start-timeout arch=arm64");
				Debug.Fatal();
			}
			Native.Yield();
		}
	}

	[NoSafePoint]
	private static void EnterSecondaryProcessor()
	{
		Native.DisableInterrupts();

		var mpidr = NormalizeMpidr(Native.MrsMpidrEl1());
		var processor = GetProcessorIndex();
		if (processor == 0)
		{
			Debug.WriteLine("M1 E smp ap.identity.invalid arch=arm64 mpidr=0x", new Hex8(mpidr));
			Debug.Fatal();
		}

		if (!SecondaryProcessorClaims.TryClaim(startedProcessorSlots, processor))
		{
			Debug.WriteLine("M1 E smp ap.duplicate arch=arm64 mpidr=0x", new Hex8(mpidr));
			Debug.Fatal();
		}

		if (Native.ReadCurrentEl() != 4)
		{
			Debug.WriteLine("M1 E smp ap.exception-level.invalid arch=arm64");
			Debug.Fatal();
		}

		Native.UseCurrentStackForExceptions();
		Native.InstallVectors();
		InterruptController.InitializeCurrentProcessor();
		Interlocked.Increment(ref startedSecondaryProcessors);
		while (Interlocked.CompareExchange(ref releaseSecondaryProcessors, 0, 0) == 0)
			Native.Yield();

		BareMetal.Scheduler.Start();
		Debug.Fatal();
	}
}
