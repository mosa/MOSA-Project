// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Services;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class InterruptDispatchTests
{
	private sealed class CallbackDriver(Action callback, Action deferredCallback = null) : BaseDeviceDriver
	{
		public override void Initialize() { }
		public override bool OnInterrupt()
		{
			callback();
			return true;
		}
		public override void OnDeferredInterrupt() => deferredCallback?.Invoke();
	}

	private sealed class ClaimDriver(Func<bool> callback) : BaseDeviceDriver
	{
		public override void Initialize() { }
		public override bool OnInterrupt() => callback();
	}

	private sealed class RegistrationDriver(Action onRegistered, Action onInterrupt) : BaseDeviceDriver
	{
		public override void Initialize() { }
		public override void OnInterruptRegistered() => onRegistered();
		public override bool OnInterrupt()
		{
			onInterrupt();
			return true;
		}
	}

	[Fact]
	public void SharedLineReportsClaimsAndInvokesEveryHandler()
	{
		var dispatch = new InterruptDispatch(16);
		var calls = 0;
		Assert.False(dispatch.ProcessTopHalf(1));
		dispatch.Add(1, new Device { DeviceDriver = new ClaimDriver(() => { calls++; return true; }) });
		dispatch.Add(1, new Device { DeviceDriver = new ClaimDriver(() => { calls++; return false; }) });
		Assert.True(dispatch.ProcessTopHalf(1));
		Assert.Equal(2, calls);

		var unclaimed = new InterruptDispatch(16);
		unclaimed.Add(1, new Device { DeviceDriver = new ClaimDriver(() => false) });
		Assert.False(unclaimed.ProcessTopHalf(1));
	}

	[Fact]
	public void StartedDriverIsNotifiedAfterHandlerIsPublished()
	{
		var dispatch = new InterruptDispatch(16);
		var interrupts = 0;
		var notifications = 0;
		var driver = new RegistrationDriver(() =>
		{
			notifications++;
			dispatch.ProcessTopHalf(1);
		}, () => interrupts++);
		var device = new Device { DeviceDriver = driver, Status = DeviceStatus.Online };
		HAL.InterruptState = 0x200;

		dispatch.AddStarted(1, device);

		Assert.Equal(1, notifications);
		Assert.Equal(1, interrupts);
		Assert.Equal(0x200u, HAL.InterruptState);
	}

	[Fact]
	public void FailedRegistrationNotificationRemovesPublishedHandler()
	{
		var dispatch = new InterruptDispatch(16);
		var driver = new RegistrationDriver(() => throw new InvalidOperationException(), () => { });
		var device = new Device { DeviceDriver = driver, Status = DeviceStatus.Online };

		Assert.Throws<InvalidOperationException>(() => dispatch.AddStarted(1, device));
		Assert.False(dispatch.HasHandlers(1));
		Assert.False(dispatch.ProcessTopHalf(1));
	}

	[Fact]
	public void DriverThatDidNotComeOnlineIsNotNotified()
	{
		var dispatch = new InterruptDispatch(16);
		var notifications = 0;
		var driver = new RegistrationDriver(() => notifications++, () => { });
		var device = new Device { DeviceDriver = driver, Status = DeviceStatus.Available };

		dispatch.AddStarted(1, device);

		Assert.Equal(0, notifications);
	}

	[Theory]
	[InlineData(0u)]
	[InlineData(512u)]
	public void DispatchRestoresInterruptStateAndPreservesRegistrationOrder(uint state)
	{
		var dispatch = new InterruptDispatch(16);
		var calls = new List<int>();
		var first = new Device { DeviceDriver = new CallbackDriver(() => { Assert.Equal(0u, HAL.InterruptState); calls.Add(1); }) };
		var second = new Device { DeviceDriver = new CallbackDriver(() => calls.Add(2)) };
		HAL.InterruptState = state;
		dispatch.Add(1, first);
		Assert.Equal(state, HAL.InterruptState);
		dispatch.Add(1, second);
		dispatch.Process(1);
		dispatch.Process(1);
		Assert.Equal(state, HAL.InterruptState);
		Assert.Equal(new[] { 1, 2, 1, 2 }, calls);
		dispatch.Remove(1, first);
		Assert.Equal(state, HAL.InterruptState);
		dispatch.Process(1);
		Assert.Equal(new[] { 1, 2, 1, 2, 2 }, calls);
	}

	[Fact]
	public void TopHalfRunsWithInterruptsDisabledAndDeferredCallbackRunsEnabled()
	{
		var dispatch = new InterruptDispatch(16);
		var calls = new List<string>();
		var device = new Device
		{
			DeviceDriver = new CallbackDriver(
				() => { Assert.Equal(0u, HAL.InterruptState); calls.Add("top"); },
				() => { Assert.Equal(0x200u, HAL.InterruptState); calls.Add("deferred"); })
		};
		HAL.InterruptState = 0x200;
		dispatch.Add(1, device);
		dispatch.ProcessTopHalf(1);
		Assert.Equal(0x200u, HAL.InterruptState);
		dispatch.ProcessDeferred(1);

		Assert.Equal(new[] { "top", "deferred" }, calls);
		Assert.Equal(0x200u, HAL.InterruptState);
	}

	[Fact]
	public void TopHalfDispatchDoesNotAllocateAfterRegistration()
	{
		var dispatch = new InterruptDispatch(16);
		var calls = 0;
		var device = new Device { DeviceDriver = new CallbackDriver(() => calls++) };
		dispatch.Add(1, device);
		dispatch.ProcessTopHalf(1);

		var before = System.GC.GetAllocatedBytesForCurrentThread();
		for (var index = 0; index < 256; index++)
			dispatch.ProcessTopHalf(1);
		var allocated = System.GC.GetAllocatedBytesForCurrentThread() - before;

		Assert.Equal(0, allocated);
		Assert.Equal(257, calls);
	}

	[Fact]
	public void TopHalvesOnDifferentIrqsSerializeSharedControllerAccess()
	{
		var dispatch = new InterruptDispatch(16);
		using var entered = new ManualResetEventSlim();
		using var release = new ManualResetEventSlim();
		using var attempted = new ManualResetEventSlim();
		var secondCalls = 0;
		dispatch.Add(1, new Device
		{
			DeviceDriver = new CallbackDriver(() =>
		{
			entered.Set();
			Assert.True(release.Wait(TimeSpan.FromSeconds(30)));
		})
		});
		dispatch.Add(12, new Device { DeviceDriver = new CallbackDriver(() => Interlocked.Increment(ref secondCalls)) });
		var first = Task.Factory.StartNew(() => dispatch.ProcessTopHalf(1), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
		Task second = null;
		try
		{
			Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));
			second = Task.Factory.StartNew(() => { attempted.Set(); dispatch.ProcessTopHalf(12); }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
			Assert.True(attempted.Wait(TimeSpan.FromSeconds(10)));
			Assert.False(second.Wait(TimeSpan.FromMilliseconds(100)));
			Assert.Equal(0, Volatile.Read(ref secondCalls));
		}
		finally
		{
			release.Set();
		}

		Assert.True(Task.WaitAll(new[] { first, second }, TimeSpan.FromSeconds(10)));
		Assert.Equal(1, secondCalls);
	}

	[Fact]
	public void TopHalfCallbackFailureRestoresInterruptState()
	{
		var dispatch = new InterruptDispatch(16);
		var device = new Device { DeviceDriver = new CallbackDriver(() => throw new InvalidOperationException()) };
		dispatch.Add(1, device);
		HAL.InterruptState = 512;

		Assert.Throws<InvalidOperationException>(() => dispatch.ProcessTopHalf(1));
		Assert.Equal(512u, HAL.InterruptState);
	}

	[Fact]
	public void CallbackFailureRestoresStateAndReleasesLock()
	{
		var dispatch = new InterruptDispatch(16);
		var device = new Device { DeviceDriver = new CallbackDriver(() => throw new InvalidOperationException()) };
		HAL.InterruptState = 512;
		dispatch.Add(1, device);
		Assert.Throws<InvalidOperationException>(() => dispatch.Process(1));
		Assert.Equal(512u, HAL.InterruptState);
		dispatch.Remove(1, device);
		dispatch.Process(1);
		Assert.Equal(512u, HAL.InterruptState);
	}

	[Fact]
	public void RemoveWaitsForInFlightCallbackAndPreventsFutureCallbacks()
	{
		var dispatch = new InterruptDispatch(16);
		using var entered = new ManualResetEventSlim();
		using var release = new ManualResetEventSlim();
		using var attempted = new ManualResetEventSlim();
		var calls = 0;
		var device = new Device
		{
			DeviceDriver = new CallbackDriver(() =>
		{
			Interlocked.Increment(ref calls);
			entered.Set();
			Assert.True(release.Wait(TimeSpan.FromSeconds(30)));
		})
		};
		dispatch.Add(1, device);
		var processing = Task.Factory.StartNew(() => dispatch.Process(1), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
		Task removal = null;
		try
		{
			Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));
			removal = Task.Factory.StartNew(() => { attempted.Set(); dispatch.Remove(1, device); }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
			Assert.True(attempted.Wait(TimeSpan.FromSeconds(10)));
			Assert.False(removal.Wait(TimeSpan.FromMilliseconds(100)));
		}
		finally
		{
			release.Set();
		}

		Assert.True(Task.WaitAll(new[] { processing, removal }, TimeSpan.FromSeconds(10)));
		dispatch.Process(1);
		Assert.Equal(1, calls);
	}
}
