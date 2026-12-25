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

	[Fact]
	public void Arm64QemuUsesRamFramebufferWhenRequested()
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.Platform = "ARM64";
		settings.QemuARM64App = "qemu-system-aarch64";
		settings.ImageFirmware = "bios";
		settings.ImageFormat = "img";
		settings.ImageFile = "test.img";
		settings.EmulatorGraphics = "ramfb";
		settings.EmulatorDisplay = false;

		var starter = new Starter(settings, new CompilerHooks());
		var launch = typeof(Starter).GetMethod("LaunchQemu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
		using var process = Assert.IsType<Process>(launch.Invoke(starter, null));

		Assert.Contains("-device ramfb", process.StartInfo.Arguments);
		Assert.DoesNotContain("-vga ", process.StartInfo.Arguments);
	}

	[Fact]
	public void Arm64QemuRejectsVirtioVgaWithActionableError()
	{
		var messages = new List<string>();
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.Platform = "ARM64";
		settings.ImageFirmware = "bios";
		settings.EmulatorGraphics = "virtio";

		var starter = new Starter(settings, new CompilerHooks { NotifyStatus = messages.Add });
		var launch = typeof(Starter).GetMethod("LaunchQemu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

		Assert.Null(launch.Invoke(starter, null));
		Assert.Contains(messages, message => message.Contains("VirtIO VGA is not supported") && message.Contains("Emulator.Graphics=ramfb"));
	}

	[Fact]
	public void Arm32QemuRejectsRamFramebuffer()
	{
		var messages = new List<string>();
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.Platform = "ARM32";
		settings.ImageFirmware = "bios";
		settings.EmulatorGraphics = "ramfb";

		var starter = new Starter(settings, new CompilerHooks { NotifyStatus = messages.Add });
		var launch = typeof(Starter).GetMethod("LaunchQemu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

		Assert.Null(launch.Invoke(starter, null));
		Assert.Contains(messages, message => message.Contains("does not support the requested graphics device 'ramfb'"));
	}

	[Fact]
	public void Arm32QemuAllowsUnspecifiedGraphicsAfterNormalization()
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.Platform = "ARM32";
		settings.QemuARM32App = "qemu-system-arm";
		settings.ImageFirmware = "bios";
		settings.ImageFormat = "bin";
		settings.ImageFile = "test.bin";
		settings.EmulatorDisplay = false;
		settings.NormalizeSettings();

		var starter = new Starter(settings, new CompilerHooks());
		var launch = typeof(Starter).GetMethod("LaunchQemu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
		using var process = Assert.IsType<Process>(launch.Invoke(starter, null));

		Assert.Contains("-M raspi2b -cpu cortex-a7", process.StartInfo.Arguments);
		Assert.DoesNotContain("-vga ", process.StartInfo.Arguments);
	}

	[Theory]
	[InlineData("std")]
	[InlineData("virtio")]
	public void Arm32QemuRejectsExplicitUnsupportedGraphics(string graphics)
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.Platform = "ARM32";
		settings.ImageFirmware = "bios";
		settings.EmulatorGraphics = graphics;

		var starter = new Starter(settings, new CompilerHooks());
		var launch = typeof(Starter).GetMethod("LaunchQemu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

		Assert.Null(launch.Invoke(starter, null));
	}

	private sealed class TestLauncher(MosaSettings settings, CompilerHooks hooks) : BaseLauncher(settings, hooks)
	{
		public Process CreateProcess(string app, string args) => CreateApplicationProcess(app, args);
	}
}
