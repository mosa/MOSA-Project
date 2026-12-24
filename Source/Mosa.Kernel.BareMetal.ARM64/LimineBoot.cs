// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Threading;
using Mosa.Kernel.BareMetal;
using Mosa.Runtime;
using Mosa.Runtime.ARM64;

namespace Mosa.Kernel.BareMetal.ARM64;

public static class LimineBoot
{
	private const uint SecondaryProcessorPollLimit = 20000000;
	private static Pointer framebufferResponse;
	private static ulong smpResponse;
	private static bool smpRequested;
	private static int startedSecondaryProcessors;
	private static int processorCount = 1;

	internal static Pointer FramebufferResponse => framebufferResponse;
	internal static int ProcessorCount => processorCount;

	public static void InitializeFramebufferResponse(ulong request)
	{
		framebufferResponse = request == 0 ? Pointer.Zero : new Pointer(request).LoadPointer(40);
	}

	public static void InitializeSmpResponse(ulong request)
	{
		smpRequested = request != 0 && new Pointer(request).Load64(192) == 0xc7b1dd30df4c8b88UL &&
			new Pointer(request).Load64(200) == 0x0a82e883a194f07bUL &&
			new Pointer(request).Load64(208) == 0x95a67b819a1b857eUL &&
			new Pointer(request).Load64(216) == 0xa0b61b723b6a73e0UL;
		smpResponse = smpRequested ? new Pointer(request).Load64(232) : 0;
	}

	public static void StartSecondaryProcessors()
	{
		if (!BootSettings.EnableSecondaryProcessors || !smpRequested)
			return;

		if (smpResponse == 0)
		{
			Debug.WriteLine("M1 E smp response.missing arch=arm64");
			Debug.Fatal();
		}

		var response = new Pointer(smpResponse);
		var cpuCount = response.Load64(24);
		var cpuArray = response.Load64(32);
		var bspMpidr = response.Load64(16);
		if (response.Load64() != 0 || response.Load64(8) != 0 || cpuCount == 0 || cpuCount > 256 ||
			cpuArray == 0 || (cpuArray & 7) != 0 || cpuArray > ulong.MaxValue - cpuCount * 8)
		{
			Debug.WriteLine("M1 E smp response.invalid arch=arm64");
			Debug.Fatal();
		}

		var entry = Intrinsic.GetDelegateMethodAddress(new Action<Pointer>(EnterSecondaryProcessor));
		if (entry.IsNull)
		{
			Debug.WriteLine("M1 E smp entry.missing arch=arm64");
			Debug.Fatal();
		}

		var expected = (int)cpuCount - 1;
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
			var mpidr = info.Load64(8);
			for (var previous = 0UL; previous < index; previous++)
			{
				var previousAddress = new Pointer(cpuArray + previous * 8).Load64();
				var previousInfo = new Pointer(previousAddress);
				if (previousInfo.Load32() == processorId || previousInfo.Load64(8) == mpidr)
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
			}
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
			if (info.Load64(8) == bspMpidr)
				continue;

			info.Store64(32, infoAddress);
			Native.Dmb();
			if (Native.AtomicCompareExchange64((info + 24).ToInt64(), entry.ToInt64(), 0) != 0)
			{
				Debug.WriteLine("M1 E smp cpu.release.failed arch=arm64");
				Debug.Fatal();
			}
		}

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

	[NoSafePoint]
	private static void EnterSecondaryProcessor(Pointer info)
	{
		if (info.IsNull)
			Debug.Fatal();

		Interlocked.Increment(ref startedSecondaryProcessors);
		while (true)
			Native.Yield();
	}
}
