// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using Mosa.Compiler.Framework;
using Mosa.Utility.Configuration;
using Mosa.Utility.Launcher;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class LauncherDiagnosticTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ApplicationDetailsAreNotReportedRegardlessOfDiagnostics(bool diagnostic)
	{
		var messages = new List<string>();
		var settings = new MosaSettings { Diagnostic = diagnostic };
		var launcher = new TestLauncher(settings, new CompilerHooks { NotifyStatus = messages.Add });

		using var process = launcher.CreateProcess("test-application", "--test-argument");

		Assert.Equal("test-application", process.StartInfo.FileName);
		Assert.Equal("--test-argument", process.StartInfo.Arguments);
		Assert.Empty(messages);
	}

	[Fact]
	public void Arm64QemuUsesVirtMachineAndVirtioDisk()
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.Platform = "ARM64";
		settings.QemuARM64App = "qemu-system-aarch64";
		settings.QemuEdk2ARM64 = typeof(LauncherDiagnosticTests).Assembly.Location;
		settings.ImageFirmware = "uefi";
		settings.ImageFormat = "img";
		settings.ImageFile = "test.img";
		settings.EmulatorNetwork = "e1000e";
		settings.EmulatorGraphics = "none";
		settings.EmulatorDisplay = false;

		var starter = new Starter(settings, new CompilerHooks());
		var launch = typeof(Starter).GetMethod("LaunchQemu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
		using var process = Assert.IsType<Process>(launch.Invoke(starter, null));
		var args = process.StartInfo.Arguments;

		Assert.Contains("-M virt,gic-version=3 -cpu cortex-a57", args);
		Assert.Contains("-drive if=none,id=mosa-disk,format=raw,file=\"test.img\"", args);
		Assert.Contains("-device virtio-blk-device,drive=mosa-disk", args);
		Assert.Contains("-drive if=pflash,format=raw,readonly=on,file=", args);
		Assert.DoesNotContain("-machine q35", args);
	}

	private sealed class TestLauncher(MosaSettings settings, CompilerHooks hooks) : BaseLauncher(settings, hooks)
	{
		public Process CreateProcess(string app, string args) => CreateApplicationProcess(app, args);
	}
}
