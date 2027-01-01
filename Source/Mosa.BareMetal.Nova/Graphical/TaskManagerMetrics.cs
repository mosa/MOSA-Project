// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Kernel.BareMetal;

namespace Mosa.BareMetal.Nova.Graphical;

/// <summary>Tick-sampled CPU utilization and allocator-page history; -1 marks an unavailable sample.</summary>
internal sealed class TaskManagerMetrics
{
	internal const int Capacity = 60;
	private readonly uint[] previousTicks = new uint[256];
	private readonly uint[] previousIdle = new uint[256];
	private readonly uint[] ticks = new uint[256];
	private readonly uint[] idle = new uint[256];
	private readonly uint[] processorTickDeltas = new uint[256];
	private readonly ulong[] processorTickSums = new ulong[256];
	private ulong elapsedCounterSum;
	private uint counterFrequency;
	private int calibratedProcessors;
	private bool initialized;
	private bool sampled;
	private uint lastSampleTime;
	private uint lastSampleSecond;
	internal readonly int[] CpuHistory = new int[Capacity];
	internal readonly int[] MemoryHistory = new int[Capacity];
	internal readonly long[] MemoryDeltaHistory = new long[Capacity];
	internal int HistoryCount { get; private set; }
	internal uint SampleCount { get; private set; }
	internal int CpuPercent { get; private set; }
	internal int MemoryPercent { get; private set; }
	internal bool CpuAvailable { get; private set; }
	internal bool MemoryAvailable { get; private set; }
	internal uint UsedPages { get; private set; }
	internal uint TotalPages { get; private set; }
	internal uint FreePages { get; private set; }
	internal uint CapacityPages => UsedPages + FreePages;

	internal static bool IsRefreshDue(uint frequency, uint elapsedCounter, uint previousSecond, uint currentSecond)
		=> frequency != 0 ? elapsedCounter >= frequency : previousSecond != currentSecond;

	internal static bool IsDesktopRefreshDue(bool wasAvailable, bool isAvailable, uint previousSecond, uint currentSecond,
		uint frequency, uint elapsedCounter) =>
		wasAvailable != isAvailable || previousSecond != currentSecond || IsRefreshDue(frequency, elapsedCounter, previousSecond, currentSecond);

	internal void SampleIfDue()
	{
		var frequency = Platform.GetPerformanceCounterFrequency();
		var now = frequency != 0 ? Platform.ReadPerformanceCounter() : 0;
		var second = frequency == 0 && Platform.TryGetTime(out var time) ? time.Second : 0u;
		var elapsedCounter = sampled && frequency != 0 ? (now - lastSampleTime) & Platform.GetPerformanceCounterMask() : 0;
		if (sampled && !IsRefreshDue(frequency, elapsedCounter, lastSampleSecond, second))
			return;

		lastSampleTime = now;
		lastSampleSecond = second;
		sampled = true;
		var processors = Scheduler.ProcessorSlotCount;
		for (var index = 0; index < processors; index++)
		{
			// Read idle first: an interrupt may occur between the two reads.
			idle[index] = Scheduler.GetProcessorIdleClockTicks(index);
			ticks[index] = Scheduler.GetProcessorClockTicks(index);
		}
		AddSample(ticks, idle, processors, PageFrameAllocator.UsedPages, PageFrameAllocator.TotalPages,
			elapsedCounter, frequency, PageFrameAllocator.FreePages);
	}

	/// <summary>Adds one sample; a nonzero counter interval and frequency also calibrate processor tick rates.</summary>
	internal void AddSample(uint[] ticks, uint[] idle, int processors, uint usedPages, uint totalPages,
		uint elapsedCounter = 0, uint frequency = 0, uint freePages = uint.MaxValue)
	{
		ulong totalDelta = 0;
		ulong idleDelta = 0;
		var calibrate = initialized && elapsedCounter != 0 && frequency != 0;
		for (var index = 0; index < processors; index++)
		{
			if (initialized)
			{
				var elapsed = unchecked(ticks[index] - previousTicks[index]);
				var idleElapsed = unchecked(idle[index] - previousIdle[index]);
				totalDelta += elapsed;
				idleDelta += Math.Min(idleElapsed, elapsed);
				processorTickDeltas[index] = elapsed;
				if (calibrate)
					processorTickSums[index] += elapsed;
			}
			previousTicks[index] = ticks[index];
			previousIdle[index] = idle[index];
		}
		if (calibrate)
		{
			calibratedProcessors = Math.Min(processors, processorTickSums.Length);
			if (counterFrequency != frequency)
			{
				for (var index = 0; index < processorTickSums.Length; index++)
					processorTickSums[index] = index < processors ? processorTickDeltas[index] : 0;
				elapsedCounterSum = 0;
				counterFrequency = frequency;
			}
			elapsedCounterSum += elapsedCounter;
			// Halving keeps each tick-rate ratio while preventing overflow on long uptimes.
			if (elapsedCounterSum >= 1UL << 40)
			{
				elapsedCounterSum >>= 1;
				for (var index = 0; index < processorTickSums.Length; index++)
					processorTickSums[index] >>= 1;
			}
		}
		initialized = true;
		CpuAvailable = totalDelta != 0;
		CpuPercent = CpuAvailable ? (int)((totalDelta - idleDelta) * 100 / totalDelta) : 0;
		var memoryDelta = MemoryAvailable && totalPages != 0 && TotalPages == totalPages
			? (long)Math.Min(usedPages, totalPages) - UsedPages : long.MinValue;
		MemoryAvailable = totalPages != 0;
		UsedPages = Math.Min(usedPages, totalPages);
		TotalPages = totalPages;
		FreePages = freePages != uint.MaxValue && freePages <= totalPages
			? freePages : TotalPages - UsedPages;
		MemoryPercent = MemoryAvailable ? (int)((ulong)UsedPages * 100 / totalPages) : 0;
		if (HistoryCount == Capacity)
		{
			for (var i = 1; i < Capacity; i++)
			{
				CpuHistory[i - 1] = CpuHistory[i];
				MemoryHistory[i - 1] = MemoryHistory[i];
				MemoryDeltaHistory[i - 1] = MemoryDeltaHistory[i];
			}
		}
		else
			HistoryCount++;
		CpuHistory[HistoryCount - 1] = CpuAvailable ? CpuPercent : -1;
		MemoryHistory[HistoryCount - 1] = MemoryAvailable ? MemoryPercent : -1;
		MemoryDeltaHistory[HistoryCount - 1] = memoryDelta;
		SampleCount = unchecked(SampleCount + 1);
	}

	/// <summary>
	/// Converts a thread's running ticks to tenths of a second using the measured tick rate of its
	/// current processor, or the average processor rate when the thread is not on a processor.
	/// </summary>
	internal bool TryGetRunTenths(uint runTicks, int processor, out ulong tenths)
	{
		tenths = 0;
		if (elapsedCounterSum == 0 || calibratedProcessors == 0)
			return false;
		ulong tickSum;
		ulong processorCount = 1;
		if (processor >= 0 && processor < calibratedProcessors && processorTickSums[processor] != 0)
			tickSum = processorTickSums[processor];
		else
		{
			tickSum = 0;
			for (var index = 0; index < calibratedProcessors; index++)
				tickSum += processorTickSums[index];
			processorCount = (ulong)calibratedProcessors;
		}
		var ticksPerThousandSeconds = tickSum * counterFrequency * 1000 / (elapsedCounterSum * processorCount);
		if (ticksPerThousandSeconds == 0)
			return false;
		tenths = runTicks * 10000UL / ticksPerThousandSeconds;
		return true;
	}
}
