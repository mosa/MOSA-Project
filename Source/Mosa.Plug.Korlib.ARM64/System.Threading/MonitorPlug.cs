// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Runtime.ARM64;
using Mosa.Runtime.Plug;

namespace Mosa.Plug.Korlib.System.Threading.ARM64;

[Mosa.Runtime.NoSafePoint]
public static class MonitorPlug
{
	private const uint OwnerMask = 0x1FFF;
	private const uint RecursionIncrement = OwnerMask + 1;

	[Plug("System.Threading.Monitor::Enter")]
	internal static void Enter(Object obj)
	{
		if (obj == null)
			throw new ArgumentNullException(nameof(obj));

		var owner = Mosa.Runtime.MonitorSupport.GetCurrentOwner();
		if (owner == 0 || owner > OwnerMask)
			throw new InvalidOperationException("Invalid monitor owner token.");

		var sync = Mosa.Runtime.Internal.GetObjectLockAndStatus(obj).ToInt64();
		while (true)
		{
			var state = (uint)Native.AtomicCompareExchange32(sync, 0, 0);
			uint next;
			if (state == 0)
				next = owner | RecursionIncrement;
			else if ((state & OwnerMask) == owner)
			{
				if (state > uint.MaxValue - RecursionIncrement)
					throw new InvalidOperationException("Monitor recursion limit exceeded.");
				next = state + RecursionIncrement;
			}
			else
			{
				Mosa.Runtime.MonitorSupport.OnContention();
				Native.Yield();
				continue;
			}
			if ((uint)Native.AtomicCompareExchange32(sync, (int)next, (int)state) == state)
			{
				if (state == 0)
					Mosa.Runtime.MonitorSupport.OnAcquired(owner);
				return;
			}
		}
	}

	[Plug("System.Threading.Monitor::ReliableEnter")]
	internal static void ReliableEnter(Object obj, ref bool lockTaken)
	{
		if (lockTaken)
			throw new ArgumentException("lockTaken must be false.", nameof(lockTaken));
		Enter(obj);
		lockTaken = true;
	}

	[Plug("System.Threading.Monitor::Exit")]
	internal static void Exit(Object obj)
	{
		if (obj == null)
			throw new ArgumentNullException(nameof(obj));

		var owner = Mosa.Runtime.MonitorSupport.GetCurrentOwner();
		var sync = Mosa.Runtime.Internal.GetObjectLockAndStatus(obj).ToInt64();
		while (true)
		{
			var state = (uint)Native.AtomicCompareExchange32(sync, 0, 0);
			if (state == 0 || (state & OwnerMask) != owner)
				throw new global::System.Threading.SynchronizationLockException();

			var next = state < 2 * RecursionIncrement ? 0 : state - RecursionIncrement;
			if ((uint)Native.AtomicCompareExchange32(sync, (int)next, (int)state) == state)
			{
				if (next == 0)
					Mosa.Runtime.MonitorSupport.OnReleased(owner);
				return;
			}
		}
	}
}
