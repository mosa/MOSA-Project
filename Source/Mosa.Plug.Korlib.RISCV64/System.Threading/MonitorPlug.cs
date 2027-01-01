// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Runtime;
using Mosa.Runtime.Plug;
using Mosa.Runtime.RISCV64;

namespace Mosa.Plug.Korlib.System.Threading.RISCV64;

[NoSafePoint]
public static class MonitorPlug
{
	private const uint OwnerMask = 0x1FFF;
	private const uint RecursionIncrement = OwnerMask + 1;

	[Plug("System.Threading.Monitor::Enter")]
	internal static void Enter(object obj)
	{
		if (obj == null)
			throw new ArgumentNullException(nameof(obj));

		var owner = MonitorSupport.GetCurrentOwner();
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
				MonitorSupport.OnContention();
				Native.Nop();
				continue;
			}

			if ((uint)Native.AtomicCompareExchange32(sync, (int)next, (int)state) == state)
			{
				if (state == 0)
					MonitorSupport.OnAcquired(owner);
				return;
			}
		}
	}

	[Plug("System.Threading.Monitor::ReliableEnter")]
	internal static void ReliableEnter(object obj, ref bool lockTaken)
	{
		if (lockTaken)
			throw new ArgumentException("lockTaken must be false.", nameof(lockTaken));
		Enter(obj);
		lockTaken = true;
	}

	[Plug("System.Threading.Monitor::Exit")]
	internal static void Exit(object obj)
	{
		if (obj == null)
			throw new ArgumentNullException(nameof(obj));

		var owner = MonitorSupport.GetCurrentOwner();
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
					MonitorSupport.OnReleased(owner);
				return;
			}
		}
	}
}
