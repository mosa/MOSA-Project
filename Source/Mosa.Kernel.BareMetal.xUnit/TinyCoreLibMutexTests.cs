// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Threading;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class TinyCoreLibMutexTests
{
	[Fact]
	public void AcquireReleaseAndInitiallyOwned()
	{
		using var mutex = new Mutex();

		Assert.True(mutex.WaitOne(0));
		mutex.ReleaseMutex();
		Assert.Throws<ApplicationException>(() => mutex.ReleaseMutex());
		Assert.True(mutex.WaitOne());
		mutex.ReleaseMutex();

		using var owned = new Mutex(true);

		owned.ReleaseMutex();
		Assert.Throws<ApplicationException>(() => owned.ReleaseMutex());
	}

	[Fact]
	public void ReentrancyRequiresEveryOwnerRelease()
	{
		using var mutex = new Mutex();

		Assert.True(mutex.WaitOne());
		Assert.True(mutex.WaitOne(0));
		mutex.ReleaseMutex();
		RunOnSecondThread(() => Assert.False(mutex.WaitOne(0)));
		mutex.ReleaseMutex();
		RunOnSecondThread(() =>
		{
			Assert.True(mutex.WaitOne(0));
			mutex.ReleaseMutex();
		});
	}

	[Fact]
	public void NonOwnerReleaseThrowsWithoutChangingOwnership()
	{
		using var mutex = new Mutex(true);

		RunOnSecondThread(() =>
		{
			Assert.Throws<ApplicationException>(() => mutex.ReleaseMutex());
			Assert.False(mutex.WaitOne(0));
		});
		mutex.ReleaseMutex();
	}

	[Theory]
	[InlineData(0)]
	[InlineData(60)]
	public void ContendedTimedWaitReturnsFalseAfterTimeout(int timeout)
	{
		using var mutex = new Mutex(true);

		try
		{
			RunOnSecondThread(() =>
			{
				var elapsed = Stopwatch.StartNew();

				Assert.False(mutex.WaitOne(timeout));
				Assert.True(elapsed.ElapsedMilliseconds >= timeout);
				Assert.True(elapsed.ElapsedMilliseconds < 5000);
				Assert.False(mutex.WaitOne(TimeSpan.FromMilliseconds(timeout), true));
			});
		}
		finally
		{
			mutex.ReleaseMutex();
		}
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void ContendedWaitBlocksUntilOwnerReleases(int overload)
	{
		using var mutex = new Mutex(true);
		using var started = new ManualResetEventSlim();
		using var acquired = new ManualResetEventSlim();
		var holders = 1;
		Exception failure = null;
		var worker = new System.Threading.Thread(() => failure = Record.Exception(() =>
		{
			started.Set();

			var success = overload switch
			{
				0 => mutex.WaitOne(),
				1 => mutex.WaitOne(-1, true),
				_ => mutex.WaitOne(TimeSpan.FromMilliseconds(-1))
			};

			Assert.True(success);

			try
			{
				Assert.Equal(1, Interlocked.Increment(ref holders));
				acquired.Set();
			}
			finally
			{
				Interlocked.Decrement(ref holders);
				mutex.ReleaseMutex();
			}
		})) { IsBackground = true };

		worker.Start();

		try
		{
			Assert.True(started.Wait(5000));
			Assert.False(acquired.Wait(100));
		}
		finally
		{
			Interlocked.Decrement(ref holders);
			mutex.ReleaseMutex();
			Assert.True(worker.Join(5000), "The contending thread did not finish.");
		}

		Assert.Null(failure);
		Assert.True(acquired.IsSet);
		Assert.Equal(0, holders);
	}

	[Fact]
	public void SimultaneousAcquisitionHasOnlyOneHolder()
	{
		var mutex = new Mutex(true);
		var start = new Barrier(2);
		var contenders = new CountdownEvent(2);
		var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
		var holders = 0;
		var acquisitions = 0;
		var failures = new Exception[2];
		var workers = new System.Threading.Thread[2];

		for (var i = 0; i < workers.Length; i++)
		{
			var index = i;

			workers[i] = new System.Threading.Thread(() => failures[index] = Record.Exception(() =>
			{
				start.SignalAndWait(timeout.Token);

				var acquired = mutex.WaitOne(0);
				if (acquired)
					mutex.ReleaseMutex();
				Assert.False(acquired);
				contenders.Signal();

				for (var iteration = 0; iteration < 2000; iteration++)
				{
					timeout.Token.ThrowIfCancellationRequested();

					while (!mutex.WaitOne(100))
						timeout.Token.ThrowIfCancellationRequested();

					try
					{
						Assert.Equal(1, Interlocked.Increment(ref holders));
						Interlocked.Increment(ref acquisitions);
					}
					finally
					{
						Interlocked.Decrement(ref holders);
						mutex.ReleaseMutex();
					}

					if ((iteration & 15) == 0)
						System.Threading.Thread.Yield();
				}
			})) { IsBackground = true };
			workers[i].Start();
		}

		var bothContended = contenders.Wait(TimeSpan.FromSeconds(30));
		mutex.ReleaseMutex();

		var allJoined = true;
		foreach (var worker in workers)
			allJoined &= worker.Join(35000);

		if (allJoined)
		{
			mutex.Dispose();
			start.Dispose();
			contenders.Dispose();
			timeout.Dispose();
		}

		Assert.True(allJoined, "The contending threads did not finish.");
		Assert.All(failures, failure => Assert.Null(failure));
		Assert.True(bothContended, "Both workers must contend for the initially owned mutex.");
		Assert.Equal(4000, acquisitions);
		Assert.Equal(0, holders);
	}

	[Fact]
	public void NamedLookupReturnsSameInstanceAndConstructorsShareOwnership()
	{
		var name = "TinyCoreLibMutex-" + Guid.NewGuid();
		using var mutex = new Mutex(true, name, out var createdNew);
		var alias = new Mutex(true, name, out var aliasCreatedNew);

		Assert.True(createdNew);
		Assert.False(aliasCreatedNew);
		Assert.Same(mutex, Mutex.OpenExisting(name));
		Assert.True(Mutex.TryOpenExisting(name, out var found));
		Assert.Same(mutex, found);
		RunOnSecondThread(() => Assert.False(alias.WaitOne(0)));
		alias.ReleaseMutex();
		Assert.Throws<ApplicationException>(() => mutex.ReleaseMutex());
		alias.Dispose();
		Assert.False(Mutex.TryOpenExisting(name, out _));
		Assert.Throws<ObjectDisposedException>(() => mutex.WaitOne(0));
	}

	[Fact]
	public void ConcurrentNamedConstructionCreatesOnlyOneState()
	{
		var name = "TinyCoreLibMutex-" + Guid.NewGuid();
		using var start = new Barrier(2);
		var instances = new Mutex[2];
		var created = new bool[2];
		var failures = new Exception[2];
		var workers = new System.Threading.Thread[2];

		for (var i = 0; i < workers.Length; i++)
		{
			var index = i;

			workers[i] = new System.Threading.Thread(() => failures[index] = Record.Exception(() =>
			{
				Assert.True(start.SignalAndWait(5000));
				instances[index] = new Mutex(false, name, out created[index]);
			})) { IsBackground = true };
			workers[i].Start();
		}

		foreach (var worker in workers)
			Assert.True(worker.Join(5000));

		Assert.All(failures, failure => Assert.Null(failure));

		using var canonical = Mutex.OpenExisting(name);

		Assert.NotEqual(created[0], created[1]);
		Assert.Same(instances[created[0] ? 0 : 1], canonical);
		Assert.True(instances[0].WaitOne(0));
		RunOnSecondThread(() => Assert.False(instances[1].WaitOne(0)));
		instances[0].ReleaseMutex();
	}

	[Fact]
	public void DisposeWhileHeldIsRejectedWithoutReleasing()
	{
		var mutex = new Mutex(true);

		Assert.Throws<InvalidOperationException>(() => mutex.Dispose());
		RunOnSecondThread(() =>
		{
			Assert.Throws<InvalidOperationException>(() => mutex.Close());
			Assert.False(mutex.WaitOne(0));
		});
		mutex.ReleaseMutex();
		mutex.Dispose();
		mutex.Dispose();
		Assert.Throws<ObjectDisposedException>(() => mutex.WaitOne(0));
		Assert.Throws<ObjectDisposedException>(() => mutex.ReleaseMutex());
	}

	[Fact]
	public void InvalidTimeoutsAreRejected()
	{
		using var mutex = new Mutex();

		Assert.Throws<ArgumentOutOfRangeException>(() => mutex.WaitOne(-2));
		Assert.Throws<ArgumentOutOfRangeException>(() => mutex.WaitOne(TimeSpan.FromMilliseconds(-2)));
	}

	private static void RunOnSecondThread(Action action)
	{
		var callerId = Environment.CurrentManagedThreadId;
		Exception failure = null;
		var worker = new System.Threading.Thread(() => failure = Record.Exception(() =>
		{
			Assert.NotEqual(callerId, Environment.CurrentManagedThreadId);
			action();
		})) { IsBackground = true };

		worker.Start();
		Assert.True(worker.Join(5000), "The second thread did not finish.");
		Assert.Null(failure);
	}
}
