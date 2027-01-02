// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class QemuExitTests
{
	[Fact]
	public void PeriodicCheckMarksAGoneChildOffAndReportsItOnce()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLabExit-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true, NoTemplateLibrary: true));
			var device = host.Devices.Register(new DeviceConfig { Name = "vm", Mac = "52-54-00-00-00-01", Kind = "virtual-qemu", Platform = "x64" });
			var child = Process.Start(new ProcessStartInfo("dotnet", "--version") { RedirectStandardOutput = true, CreateNoWindow = true });
			child.WaitForExit();

			var exits = 0;
			var qemu = new QemuDevice(device);
			qemu.Exited += _ => Interlocked.Increment(ref exits);
			qemu.Attach(child);
			device.Qemu = qemu;
			device.SetPowerState("on", DateTimeOffset.Now);

			host.CheckQemuChildren();
			host.CheckQemuChildren();

			Assert.Equal("off", device.PowerStage);
			Assert.Null(device.PowerSince);
			Assert.Equal(1, Volatile.Read(ref exits));
		}
		finally
		{
			Directory.Delete(home, true);
		}
	}

	[Fact]
	public void DisposingAnExitedChildReportsItsExit()
	{
		var device = new Device("");
		var child = Process.Start(new ProcessStartInfo("dotnet", "--version") { RedirectStandardOutput = true, CreateNoWindow = true });
		child.WaitForExit();
		var qemu = new QemuDevice(device);
		var exits = 0;
		qemu.Exited += _ => Interlocked.Increment(ref exits);
		qemu.Attach(child);

		qemu.Dispose();

		Assert.Equal(1, exits);
	}

	[Fact]
	public async Task DisposeWaitsForConcurrentExitDelivery()
	{
		var device = new Device("");
		var child = Process.Start(new ProcessStartInfo("dotnet", "--version") { RedirectStandardOutput = true, CreateNoWindow = true });
		child.WaitForExit();
		var qemu = new QemuDevice(device);
		using var release = new ManualResetEventSlim();
		var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var disposing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var exits = 0;
		qemu.Exited += _ => { entered.TrySetResult(); release.Wait(); };
		qemu.Exited += _ => Interlocked.Increment(ref exits);
		qemu.Attach(child);

		var report = Task.Factory.StartNew(qemu.ReportExit, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
		Task disposal = null;

		try
		{
			await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
			disposal = Task.Factory.StartNew(() => { disposing.SetResult(); qemu.Dispose(); }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
			await disposing.Task.WaitAsync(TimeSpan.FromSeconds(5));
			Assert.NotSame(disposal, await Task.WhenAny(disposal, Task.Delay(250)));
		}
		finally
		{
			release.Set();
			await report.WaitAsync(TimeSpan.FromSeconds(5));

			if (disposal != null)
				await disposal.WaitAsync(TimeSpan.FromSeconds(5));
			else
				qemu.Dispose();
		}

		Assert.Equal(1, exits);
	}
}
