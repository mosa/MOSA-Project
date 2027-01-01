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
	[InlineData(true, "M1 I smp x86_scheduler.enabled", false)]
	[InlineData(true, "##PASS##", true)]
	[InlineData(true, "##KILL##", true)]
	[InlineData(true, "prefix ##FAIL## suffix", true)]
	[InlineData(false, "M1 I smp x86_scheduler.enabled", true)]
	public void SerialOutputFilterPreservesMarkerLines(bool markersOnly, string line, bool visible)
	{
		var messages = new List<string>();
		var settings = new MosaSettings { LauncherSerialMarkersOnly = markersOnly };
		var starter = new Starter(settings, new CompilerHooks { NotifyStatus = messages.Add });
		var output = typeof(Starter).GetMethod("OutputSerialLine", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

		output.Invoke(starter, new object[] { line });

		if (visible)
			Assert.Equal(line, Assert.Single(messages));
		else
			Assert.Empty(messages);
	}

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

	[Theory]
	[InlineData("x86", "Core2", "core2duo")]
	[InlineData("x86", "Base", "core2duo")]
	[InlineData("x86", "SandyBridge", "SandyBridge")]
	[InlineData("x86", "Haswell", "Haswell")]
	[InlineData("x86", "Modern", "Haswell")]
	[InlineData("x86", null, "Haswell")]
	[InlineData("x64", "Core2", "core2duo")]
	[InlineData("x64", "Base", "core2duo")]
	[InlineData("x64", "SandyBridge", "SandyBridge")]
	[InlineData("x64", "Haswell", "Haswell")]
	[InlineData("x64", "Modern", "Haswell")]
	[InlineData("x64", null, "Haswell")]
	public void QemuCpuModelMatchesGeneration(string platform, string generation, string model)
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.Platform = platform;
		if (generation != null)
			settings.CpuGeneration = generation;

		settings.QemuX86App = "qemu-system-i386";
		settings.QemuX64App = "qemu-system-x86_64";
		settings.ImageFirmware = "bios";
		settings.ImageFormat = "img";
		settings.ImageFile = "test.img";
		settings.Emulator = "qemu";
		settings.EmulatorGraphics = "none";
		settings.EmulatorDisplay = false;
		settings.EmulatorCores = 2;

		var starter = new Starter(settings, new CompilerHooks());
		using var process = starter.LaunchVM();
		var vendor = platform == "x64" ? ",vendor=GenuineIntel" : string.Empty;
		var features = ",-pcid,-tsc-deadline,-hle,-invpcid,-rtm" + (platform == "x86" ? ",-lm" : string.Empty);

		Assert.NotNull(process);
		Assert.Contains($"-cpu {model}{features}{vendor} ", process.StartInfo.Arguments);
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

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Arm64QemuUsesNoDefaultVgaAndBoundsSoftwareTranslationCache(bool acceleration)
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.Platform = "ARM64";
		settings.QemuARM64App = "qemu-system-aarch64";
		settings.ImageFirmware = "bios";
		settings.ImageFormat = "bin";
		settings.ImageFile = "test.bin";
		settings.EmulatorDisplay = false;
		settings.EmulatorAcceleration = acceleration;
		settings.NormalizeSettings();

		var starter = new Starter(settings, new CompilerHooks());
		using var process = starter.LaunchVM();
		var args = process.StartInfo.Arguments;

		Assert.DoesNotContain("-vga ", args);
		Assert.DoesNotContain("-device ramfb", args);
		if (acceleration)
			Assert.DoesNotContain("-accel tcg", args);
		else
			Assert.Contains("-accel tcg,tb-size=64", args);
	}

	[Theory]
	[InlineData("std")]
	[InlineData("cirrus")]
	[InlineData("vmware")]
	public void Arm64QemuRejectsExplicitPcVga(string graphics)
	{
		var messages = new List<string>();
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.Platform = "ARM64";
		settings.ImageFirmware = "bios";
		settings.EmulatorGraphics = graphics;

		var starter = new Starter(settings, new CompilerHooks { NotifyStatus = messages.Add });

		Assert.Null(starter.LaunchVM());
		Assert.Contains(messages, message => message.Contains(graphics) && message.Contains("ramfb or none"));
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

	[Fact]
	public void RISCV64QemuUsesRamfbAndConfiguredMemory()
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.LoadArguments(new[] { "-riscv64", "-graphics", "ramfb", "-bootoptions", "ui=gui windowsdisplay=ramfb" });
		settings.NormalizeSettings();
		settings.QemuRISCV64App = "qemu-system-riscv64";
		settings.OutputFile = "test.elf";
		settings.EmulatorDisplay = false;

		var starter = new Starter(settings, new CompilerHooks());
		using var process = starter.LaunchVM();
		var arguments = process.StartInfo.Arguments;

		Assert.Contains("-M virt -m 256M -smp 1", arguments);
		Assert.Contains("-device ramfb", arguments);
		Assert.Contains("-display none", arguments);
		Assert.Contains("-kernel \"test.elf\"", arguments);
	}

	[Fact]
	public void RISCV64QemuAttachesDistinctModernVirtIODevices()
	{
		var disk = Path.GetTempFileName();
		try
		{
			var settings = new MosaSettings();
			settings.SetDefaultSettings();
			settings.LoadArguments(new[] { "-riscv64", "-virtio-net-mmio", "-input", "virtio", "-graphics", "ramfb", "-data-disk", disk, "-bootoptions", "ui=gui windowsdisplay=ramfb" });
			settings.NormalizeSettings();
			settings.QemuRISCV64App = "qemu-system-riscv64";
			settings.OutputFile = "test.elf";
			settings.EmulatorDisplay = false;

			var starter = new Starter(settings, new CompilerHooks());
			using var process = starter.LaunchVM();
			var arguments = process.StartInfo.Arguments;

			Assert.Contains("-global virtio-mmio.force-legacy=off", arguments);
			Assert.Contains("virtio-net-device,netdev=mosa-net,bus=virtio-mmio-bus.0", arguments);
			Assert.Contains("virtio-keyboard-device,id=mosa-kbd,bus=virtio-mmio-bus.1", arguments);
			Assert.Contains("virtio-mouse-device,id=mosa-mouse,bus=virtio-mmio-bus.2", arguments);
			Assert.Contains("virtio-blk-device,drive=mosa-data,bus=virtio-mmio-bus.3", arguments);
			Assert.Contains("readonly=on", arguments);
		}
		finally
		{
			File.Delete(disk);
		}
	}

	[Fact]
	public void RISCV64QemuRejectsRamfbWithConsoleMemory()
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.Platform = "RISCV64";
		settings.QemuRISCV64App = "qemu-system-riscv64";
		settings.ImageFirmware = "none";
		settings.ImageFormat = "bin";
		settings.ImageFile = "test.elf";
		settings.EmulatorGraphics = "ramfb";
		settings.EmulatorMemory = 128;
		settings.EmulatorCores = 1;
		settings.EmulatorNetwork = "none";

		Assert.Throws<NotSupportedException>(() => new Starter(settings, new CompilerHooks()));
	}

	private sealed class TestLauncher(MosaSettings settings, CompilerHooks hooks) : BaseLauncher(settings, hooks)
	{
		public Process CreateProcess(string app, string args) => CreateApplicationProcess(app, args);
	}
}
