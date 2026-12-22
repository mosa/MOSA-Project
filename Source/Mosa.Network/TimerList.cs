// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Network;

public interface INetworkTimerTarget
{
	void OnNetworkTimer(ulong nowMilliseconds);
}

/// <summary>Fixed-capacity, single-owner timer list using monotonic millisecond timestamps.</summary>
public sealed class TimerList
{
	private struct Entry
	{
		public INetworkTimerTarget Target;
		public ulong Started;
		public ulong Delay;
		public bool Deferred;
	}

	private readonly Entry[] entries;
	private bool ticking;

	public int Count { get; private set; }
	public int Capacity => entries.Length;

	public TimerList(int capacity)
	{
		if (capacity <= 0)
			throw new ArgumentOutOfRangeException(nameof(capacity));
		entries = new Entry[capacity];
	}

	/// <summary>Schedules or replaces a target's one-shot timer without allocating.</summary>
	public bool Schedule(INetworkTimerTarget target, ulong nowMilliseconds, ulong delayMilliseconds)
	{
		if (target == null)
			return false;
		var available = -1;
		for (var i = 0; i < entries.Length; i++)
		{
			if (entries[i].Target == target)
			{
				entries[i].Started = nowMilliseconds;
				entries[i].Delay = delayMilliseconds;
				entries[i].Deferred = ticking;
				return true;
			}
			if (entries[i].Target == null && available < 0)
				available = i;
		}
		if (available < 0)
			return false;
		entries[available].Target = target;
		entries[available].Started = nowMilliseconds;
		entries[available].Delay = delayMilliseconds;
		entries[available].Deferred = ticking;
		Count++;
		return true;
	}

	public bool Cancel(INetworkTimerTarget target)
	{
		if (target == null)
			return false;
		for (var i = 0; i < entries.Length; i++)
		{
			if (entries[i].Target != target)
				continue;
			entries[i].Target = null;
			Count--;
			return true;
		}
		return false;
	}

	/// <summary>Runs due timers once; timers scheduled by callbacks run on a later tick.</summary>
	public void Tick(ulong nowMilliseconds)
	{
		if (ticking)
			throw new InvalidOperationException("Network timer list cannot be ticked recursively");
		ticking = true;
		try
		{
			for (var i = 0; i < entries.Length; i++)
			{
				var target = entries[i].Target;
				if (target == null || entries[i].Deferred || unchecked(nowMilliseconds - entries[i].Started) < entries[i].Delay)
					continue;
				entries[i].Target = null;
				Count--;
				target.OnNetworkTimer(nowMilliseconds);
			}
		}
		finally
		{
			for (var i = 0; i < entries.Length; i++)
				entries[i].Deferred = false;
			ticking = false;
		}
	}
}
