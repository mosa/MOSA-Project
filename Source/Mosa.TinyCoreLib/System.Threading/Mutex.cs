// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics.CodeAnalysis;

namespace System.Threading;

public sealed class Mutex : WaitHandle
{
	private sealed class MutexState
	{
		// Zero means unowned; -1 means disposed. Positive values identify the owning thread.
		public int Owner;
		public int RecursionCount;
	}

	private static readonly object registryLock = new object();
	private static Mutex[] namedMutexes = new Mutex[0];

	private readonly string? name;
	private readonly MutexState state;

	public Mutex()
		: this(false)
	{
	}

	public Mutex(bool initiallyOwned)
		: this(initiallyOwned, null, out _)
	{
	}

	public Mutex(bool initiallyOwned, string? name)
		: this(initiallyOwned, name, out _)
	{
	}

	public Mutex(bool initiallyOwned, string? name, out bool createdNew)
	{
		if (name != null && name.Length != 0)
			ValidateName(name);

		lock (registryLock)
		{
			if (name != null && name.Length != 0)
			{
				var existing = FindNamed(name);

				if (existing != null)
				{
					this.name = existing.name;
					state = existing.state;
					createdNew = false;
					return;
				}
			}

			this.name = name == null || name.Length == 0 ? null : name;
			state = new MutexState();
			createdNew = true;

			if (initiallyOwned)
			{
				state.Owner = GetCurrentThreadId();
				state.RecursionCount = 1;
				OnAcquired(state.Owner);
			}

			if (this.name != null)
				AddNamed(this);
		}
	}

	public static Mutex OpenExisting(string name)
	{
		if (!TryOpenExisting(name, out var result))
			throw new WaitHandleCannotBeOpenedException();

		return result;
	}

	public void ReleaseMutex()
	{
		ThrowIfDisposed();

		if (Interlocked.CompareExchange(ref state.Owner, 0, 0) != GetCurrentThreadId())
			throw new ApplicationException("The current thread does not own the mutex.");

		state.RecursionCount--;
		if (state.RecursionCount == 0)
		{
			OnReleased(GetCurrentThreadId());
			Interlocked.Exchange(ref state.Owner, 0);
		}
	}

	public static bool TryOpenExisting(string name, [NotNullWhen(true)] out Mutex? result)
	{
		if (name == null)
			throw new ArgumentNullException(nameof(name));

		if (name.Length == 0)
			throw new ArgumentException("The name cannot be empty.", nameof(name));

		ValidateName(name);

		lock (registryLock)
		{
			result = FindNamed(name);
			return result != null;
		}
	}

	public override bool WaitOne()
	{
		return WaitOne(-1, false);
	}

	public override bool WaitOne(int millisecondsTimeout)
	{
		return WaitOne(millisecondsTimeout, false);
	}

	public override bool WaitOne(int millisecondsTimeout, bool exitContext)
	{
		ValidateTimeout(millisecondsTimeout);
		ThrowIfDisposed();

		if (TryAcquire())
			return true;

		if (millisecondsTimeout == 0)
			return false;

		var start = millisecondsTimeout == -1 ? 0 : GetTickCount();
		// Include one clock quantum so the unknown phase of the first reading cannot expire early.
		var duration = millisecondsTimeout == -1 ? 0u : (uint)millisecondsTimeout + (uint)GetClockResolution();
		var spins = 0;

		while (true)
		{
			if (millisecondsTimeout != -1 && unchecked((uint)(GetTickCount() - start)) >= duration)
				return false;

			if (TryAcquire())
				return true;

			// There is no mutex wait queue yet. Retry briefly, then use the existing
			// scheduler yield path on every retry instead of spinning indefinitely.
			if (spins < 16)
				spins++;
			else
				Thread.Yield();
		}
	}

	public override bool WaitOne(TimeSpan timeout)
	{
		return WaitOne(timeout, false);
	}

	public override bool WaitOne(TimeSpan timeout, bool exitContext)
	{
		var ticks = timeout.Ticks;
		if (ticks == -10000000)
			return WaitOne(-1, exitContext);

		if (ticks < -10000000 || ticks > (long)int.MaxValue * TimeSpan.TicksPerMillisecond)
			throw new ArgumentOutOfRangeException(nameof(timeout));

		return WaitOne((int)(ticks / TimeSpan.TicksPerMillisecond), exitContext);
	}

	public override void Close()
	{
		Dispose(true);
	}

	protected override void Dispose(bool explicitDisposing)
	{
		lock (registryLock)
		{
			var owner = Interlocked.CompareExchange(ref state.Owner, -1, 0);

			if (owner == -1)
				return;

			// Unlike .NET's independent native handles, named aliases share lifetime.
			// Reject closing a held mutex; the owner must release it before disposal.
			if (owner != 0)
				throw new InvalidOperationException("A held mutex must be released before disposal.");

			if (name != null)
				RemoveNamed(this);
		}

		base.Dispose(explicitDisposing);
	}

	private bool TryAcquire()
	{
		var threadId = GetCurrentThreadId();
		var owner = Interlocked.CompareExchange(ref state.Owner, threadId, 0);

		if (owner == -1)
			throw new ObjectDisposedException(nameof(Mutex));

		if (owner == 0)
		{
			state.RecursionCount = 1;
			OnAcquired(threadId);
			return true;
		}

		if (owner == threadId)
		{
			if (state.RecursionCount == int.MaxValue)
				throw new OverflowException("Mutex recursion limit exceeded.");

			state.RecursionCount++;
			return true;
		}

		return false;
	}

	// The kernel plugs these helpers because TinyCoreLib's thread and clock APIs are stubs.
	private static int GetCurrentThreadId() => Environment.CurrentManagedThreadId;

	private static int GetTickCount() => unchecked((int)(System.Diagnostics.Stopwatch.GetElapsedTime(0).Ticks / TimeSpan.TicksPerMillisecond));

	private static int GetClockResolution() => 1;

	// Kernel hooks prevent a held mutex's thread token from being recycled.
	private static void OnAcquired(int owner)
	{ }

	private static void OnReleased(int owner)
	{ }

	private void ThrowIfDisposed()
	{
		if (Interlocked.CompareExchange(ref state.Owner, 0, 0) == -1)
			throw new ObjectDisposedException(nameof(Mutex));
	}

	private static void ValidateTimeout(int millisecondsTimeout)
	{
		if (millisecondsTimeout < -1)
			throw new ArgumentOutOfRangeException(nameof(millisecondsTimeout));
	}

	private static void ValidateName(string name)
	{
		if (name.IndexOf('\\') >= 0)
			throw new ArgumentException("The name cannot contain backslash characters.", nameof(name));
	}

	private static Mutex? FindNamed(string name)
	{
		for (var i = 0; i < namedMutexes.Length; i++)
		{
			if (namedMutexes[i].name == name)
				return namedMutexes[i];
		}

		return null;
	}

	private static void AddNamed(Mutex mutex)
	{
		var expanded = new Mutex[namedMutexes.Length + 1];
		for (var i = 0; i < namedMutexes.Length; i++)
			expanded[i] = namedMutexes[i];

		expanded[namedMutexes.Length] = mutex;
		namedMutexes = expanded;
	}

	private static void RemoveNamed(Mutex mutex)
	{
		var index = -1;
		for (var i = 0; i < namedMutexes.Length; i++)
		{
			if (namedMutexes[i].state == mutex.state)
			{
				index = i;
				break;
			}
		}

		if (index < 0)
			return;

		var reduced = new Mutex[namedMutexes.Length - 1];
		for (var i = 0; i < index; i++)
			reduced[i] = namedMutexes[i];

		for (var i = index + 1; i < namedMutexes.Length; i++)
			reduced[i - 1] = namedMutexes[i];

		namedMutexes = reduced;
	}
}
