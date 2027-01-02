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
}
