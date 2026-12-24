// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics.CodeAnalysis;

namespace System.Threading;

public sealed class Mutex : WaitHandle
{
	private sealed class MutexState
	{
		public bool Disposed;
		public int Owner;
		public int RecursionCount;
	}

	private static Mutex[] namedMutexes = new Mutex[0];

	private readonly string? name;
	private readonly MutexState state;

	public Mutex()
		: this(false)
	{
	}

	public Mutex(bool initiallyOwned)
	{
		state = new MutexState();
		if (initiallyOwned)
		{
			state.Owner = 1;
			state.RecursionCount = 1;
		}
	}

	public Mutex(bool initiallyOwned, string? name)
		: this(initiallyOwned, name, out _)
	{
	}

	public Mutex(bool initiallyOwned, string? name, out bool createdNew)
	{
		if (name == null || name.Length == 0)
		{
			this.name = null;
			state = new MutexState();
			createdNew = true;
		}
		else
		{
			ValidateName(name);

			var existing = FindNamed(name);
			if (existing != null)
			{
				this.name = existing.name;
				state = existing.state;
				createdNew = false;
				return;
			}

			this.name = name;
			state = new MutexState();
			AddNamed(this);
			createdNew = true;
		}

		if (initiallyOwned)
		{
			state.Owner = 1;
			state.RecursionCount = 1;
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

		if (state.Owner == 0)
			throw new SynchronizationLockException("The current thread does not own the mutex.");

		state.RecursionCount--;
		if (state.RecursionCount == 0)
			state.Owner = 0;
	}

	public static bool TryOpenExisting(string name, [NotNullWhen(true)] out Mutex? result)
	{
		if (name == null)
			throw new ArgumentNullException(nameof(name));

		if (name.Length == 0)
			throw new ArgumentException("The name cannot be empty.", nameof(name));

		ValidateName(name);
		result = FindNamed(name);
		return result != null;
	}

	public override bool WaitOne()
	{
		return TryAcquire();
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

		var spinLimit = millisecondsTimeout == -1
			? 0L
			: (long)millisecondsTimeout * 1000;

		while (millisecondsTimeout == -1 || spinLimit-- > 0)
		{
			if (TryAcquire())
				return true;

			Thread.Yield();
		}

		return false;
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
		if (state.Disposed)
			return;

		state.Disposed = true;
		state.Owner = 0;
		state.RecursionCount = 0;

		if (name != null)
			RemoveNamed(this);

		base.Dispose(explicitDisposing);
	}

	private bool TryAcquire()
	{
		ThrowIfDisposed();

		if (state.Owner == 0)
		{
			state.Owner = 1;
			state.RecursionCount = 1;
			return true;
		}

		if (state.Owner == 1)
		{
			state.RecursionCount++;
			return true;
		}

		return false;
	}

	private void ThrowIfDisposed()
	{
		if (state.Disposed)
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
			if (!namedMutexes[i].state.Disposed && namedMutexes[i].name == name)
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
			if (namedMutexes[i] == mutex)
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
