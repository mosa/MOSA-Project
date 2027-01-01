// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

[NoSafePoint]
internal static class IdleWakeupState
{
	private const int Busy = 0;
	private const int Idle = 1;
	private const int Pending = 2;

	internal static void Publish(ref int state) => Interlocked.CompareExchange(ref state, Idle, Busy);

	internal static bool IsIdle(ref int state) => Interlocked.CompareExchange(ref state, Busy, Busy) != Busy;

	internal static bool TryClaim(ref int state) => Interlocked.CompareExchange(ref state, Pending, Idle) == Idle;

	// A claimed wakeup must be handled before the idle thread can dispatch real work.
	internal static bool TryLeave(ref int state) => Interlocked.CompareExchange(ref state, Busy, Idle) != Pending;

	internal static bool Complete(ref int state) => Interlocked.CompareExchange(ref state, Busy, Pending) == Pending;
}
