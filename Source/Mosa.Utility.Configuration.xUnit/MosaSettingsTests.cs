// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Utility.Configuration.xUnit;

public class MosaSettingsTests
{
	[Fact]
	public void RISCV64UsesValidatedQemuVirtDefaults()
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.LoadArguments(new[] { "-riscv64" });
		settings.NormalizeSettings();
		settings.ResolveDefaults();

		Assert.Equal("RISCV64", settings.Platform);
		Assert.Equal(0x80200000UL, settings.BaseAddress);
		Assert.Equal(0x88000000L, settings.InitialStackLocation);
		Assert.Equal("bin", settings.ImageFormat);
		Assert.Equal("none", settings.ImageFirmware);
		Assert.Equal(128, settings.EmulatorMemory);
		Assert.Equal(1, settings.EmulatorCores);
		Assert.Equal("virt", settings.EmulatorMachine);
	}

	[Fact]
	public void RISCV64PreservesExplicitLayoutAndRejectsUnsupportedGeometry()
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.LoadArguments(new[] { "-riscv64", "-base", "2150105088", "-s", "Compiler.InitialStackAddress=2281668608" });
		settings.NormalizeSettings();
		settings.ResolveDefaults();
		Assert.Equal(0x80280000UL, settings.BaseAddress);
		Assert.Equal(0x87FF8000L, settings.InitialStackLocation);

		var ramStart = new MosaSettings();
		ramStart.SetDefaultSettings();
		ramStart.LoadArguments(new[] { "-riscv64", "-base", "2147483648" });
		ramStart.NormalizeSettings();
		Assert.Equal(0x80000000UL, ramStart.BaseAddress);

		foreach (var arguments in new[] {
			new[] { "-riscv64", "-cores", "2" },
			new[] { "-riscv64", "-img" },
			new[] { "-riscv64", "-bios" },
			new[] { "-riscv64", "-base", "4194304" },
			new[] { "-riscv64", "-base", "2147483664" },
			new[] { "-riscv64", "-s", "Compiler.InitialStackAddress=2281709568" },
			new[] { "-riscv64", "-s", "Compiler.InitialStackAddress=2281664528" },
			new[] { "-riscv64", "-s", "Compiler.InitialStackAddress=2147504128" },
			new[] { "-riscv64", "-base", "2281664512" },
		})
		{
			var unsupported = new MosaSettings();
			unsupported.SetDefaultSettings();
			unsupported.LoadArguments(arguments);
			Assert.Throws<NotSupportedException>(() => unsupported.NormalizeSettings());
		}
	}

	[Fact]
	public void RISCV64RamfbUsesLargerCoherentMemoryProfile()
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.LoadArguments(new[] { "-riscv64", "-graphics", "ramfb", "-bootoptions", "ui=gui windowsdisplay=ramfb" });
		settings.NormalizeSettings();

		Assert.Equal(256, settings.EmulatorMemory);
		Assert.Equal(0x90000000L, settings.InitialStackLocation);
		Assert.Equal("ramfb", settings.EmulatorGraphics);

		var explicitLayout = new MosaSettings();
		explicitLayout.SetDefaultSettings();
		explicitLayout.LoadArguments(new[] { "-riscv64", "-graphics", "ramfb", "-memory", "256", "-bootoptions", "ui=gui,windowsdisplay=ramfb", "-s", "Compiler.InitialStackAddress=2414870528" });
		explicitLayout.NormalizeSettings();
		Assert.Equal(0x8FF00000L, explicitLayout.InitialStackLocation);
	}

	[Fact]
	public void RISCV64RejectsMismatchedRamfbMemoryAndUnsupportedGraphics()
	{
		foreach (var arguments in new[] {
			new[] { "-riscv64", "-graphics", "ramfb", "-memory", "128", "-bootoptions", "ui=gui windowsdisplay=ramfb" },
			new[] { "-riscv64", "-graphics", "ramfb" },
			new[] { "-riscv64", "-bootoptions", "ui=gui windowsdisplay=ramfb" },
			new[] { "-riscv64", "-bootoptions", "ui=gui ui=console" },
			new[] { "-riscv64", "-input", "virtio", "-bootoptions", "ui=console" },
			new[] { "-riscv64", "-graphics", "virtio" },
			new[] { "-riscv64", "-memory", "512" },
		})
		{
			var settings = new MosaSettings();
			settings.SetDefaultSettings();
			settings.LoadArguments(arguments);
			Assert.Throws<NotSupportedException>(() => settings.NormalizeSettings());
		}
	}

	[Fact]
	public void RISCV64VirtIODevicesRequireCompleteCoherentProfile()
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.LoadArguments(new[] { "-riscv64", "-virtio-net-mmio", "-input", "virtio", "-graphics", "ramfb", "-bootoptions", "serialdebug ui=gui windowsdisplay=ramfb" });
		settings.NormalizeSettings();

		Assert.Equal("virtio-net-mmio", settings.EmulatorNetwork);
		Assert.Equal("virtio", settings.EmulatorInput);
		Assert.Equal(256, settings.EmulatorMemory);
		Assert.Contains("virtio=mmio", settings.OSBootOptions);
		Assert.Contains("virtio-dma=coherent", settings.OSBootOptions);
		Assert.Contains("serialdebug", settings.OSBootOptions);

		foreach (var option in new[] { "virtio=pci", "virtio-dma=identity" })
		{
			var invalid = new MosaSettings();
			invalid.SetDefaultSettings();
			invalid.LoadArguments(new[] { "-riscv64", "-virtio-net-mmio", "-bootoptions", option });
			Assert.Throws<NotSupportedException>(() => invalid.NormalizeSettings());
		}
	}

	[Fact]
	public void RISCV64ConsoleDevicesAndOutputOnlyGuiRemainSupported()
	{
		var console = new MosaSettings();
		console.SetDefaultSettings();
		console.LoadArguments(new[] { "-riscv64", "-virtio-net-mmio", "-data-disk", "disk.img", "-bootoptions", "ui=console serialdebug" });
		console.NormalizeSettings();
		Assert.Contains("virtio=mmio", console.OSBootOptions);

		var outputOnly = new MosaSettings();
		outputOnly.SetDefaultSettings();
		outputOnly.LoadArguments(new[] { "-riscv64", "-graphics", "ramfb", "-bootoptions", "ui=gui windowsdisplay=ramfb" });
		outputOnly.NormalizeSettings();
		Assert.Equal("none", outputOnly.EmulatorInput);
	}

	[Fact]
	public void RISCV64UsesProducedPlugAssemblyNames()
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.LoadArguments(new[] { "-riscv64" });
		settings.NormalizeSettings();
		settings.ClearSourceFiles();
		settings.AddStandardPlugs();

		Assert.Contains("Mosa.Plug.Korlib.riscv64.dll", settings.SourceFiles);
		Assert.Contains("Mosa.Kernel.BareMetal.RISCV64.dll", settings.SourceFiles);
	}

	[Theory]
	[InlineData("x86")]
	[InlineData("x64")]
	public void CpuGenerationDefaultsToModern(string platform)
	{
		var settings = new MosaSettings { Platform = platform };
		Assert.Equal("Modern", settings.CpuGeneration);
		settings.SetDefaultSettings();
		settings.Platform = platform;
		settings.ResolveDefaults();
		Assert.Equal("Modern", settings.CpuGeneration);
	}

	[Theory]
	[InlineData("Core2")]
	[InlineData("SandyBridge")]
	[InlineData("Haswell")]
	[InlineData("Base")]
	[InlineData("Modern")]
	public void CpuGenerationAcceptsEachExactValue(string generation)
	{
		foreach (var platform in new[] { "-x86", "-x64" })
		{
			var settings = new MosaSettings();
			settings.LoadArguments(new[] { platform, "-gen", generation });
			settings.ResolveDefaults();
			Assert.Equal(generation, settings.CpuGeneration);
		}
	}

	[Theory]
	[InlineData("-x86", false)]
	[InlineData("-x86", true)]
	[InlineData("-x64", false)]
	[InlineData("-x64", true)]
	public void CpuGenerationIsIndependentOfPlatformArgumentOrder(string platform, bool generationFirst)
	{
		var settings = new MosaSettings();
		settings.LoadArguments(generationFirst
			? new[] { "-gen", "Haswell", platform }
			: new[] { platform, "-gen", "Haswell" });
		settings.NormalizeSettings();
		settings.ResolveDefaults();
		Assert.Equal(platform == "-x86" ? "x86" : "x64", settings.Platform);
		Assert.Equal("Haswell", settings.CpuGeneration);
	}

	[Theory]
	[InlineData(false, "Haswell")]
	[InlineData(true, "Core2")]
	public void LastGenerationAssignmentWins(bool shortcutFirst, string expected)
	{
		var settings = new MosaSettings();
		settings.LoadArguments(shortcutFirst
			? new[] { "-gen", "Haswell", "-s", "Compiler.CpuGeneration=Core2" }
			: new[] { "-s", "Compiler.CpuGeneration=Core2", "-gen", "Haswell" });
		settings.ResolveDefaults();
		Assert.Equal(expected, settings.CpuGeneration);
	}

	[Theory]
	[InlineData("x86", "unknown")]
	[InlineData("x64", "unknown")]
	[InlineData("ARM32", "v7")]
	[InlineData("ARM64", "FutureArm")]
	public void CpuGenerationRemainsOpaqueToSharedSettings(string platform, string generation)
	{
		var settings = new MosaSettings { Platform = platform, CpuGeneration = generation };

		settings.ResolveDefaults();

		Assert.Equal(generation, settings.CpuGeneration);
	}

	[Theory]
	[InlineData("-arm32", false)]
	[InlineData("-arm32", true)]
	[InlineData("-arm64", false)]
	[InlineData("-arm64", true)]
	public void ArmAcceptsArbitraryGenerationInEitherOrder(string platform, bool generationFirst)
	{
		foreach (var option in new[] { "-gen", "-s" })
		{
			var value = option == "-gen" ? "FutureArm" : "Compiler.CpuGeneration=FutureArm";
			var settings = new MosaSettings();
			settings.LoadArguments(generationFirst
				? new[] { option, value, platform }
				: new[] { platform, option, value });
			settings.ResolveDefaults();
			Assert.Equal("FutureArm", settings.CpuGeneration);
		}
	}

	[Fact]
	public void SerialOutputDefaultsToMarkersAndDebugEnablesAllOutput()
	{
		var settings = new MosaSettings();
		Assert.True(settings.LauncherSerialMarkersOnly);

		settings.LoadArguments(new[] { "-debug" });
		Assert.True(settings.LauncherSerial);
		Assert.False(settings.LauncherSerialMarkersOnly);

		settings.LoadArguments(new[] { "-serial-output-markers" });
		Assert.True(settings.LauncherSerialMarkersOnly);
		settings.LoadArguments(new[] { "-serial-output-all" });
		Assert.False(settings.LauncherSerialMarkersOnly);
	}

	[Theory]
	[InlineData("-serial-debug-log", false)]
	[InlineData("-validate-serial-log", true)]
	public void SerialLogArgumentsSharePathAndDistinguishOfflineMode(string argument, bool offline)
	{
		var settings = new MosaSettings();

		settings.LoadArguments(new[] { argument, "serial.log", "-validation-checks", "rules.txt" });

		Assert.Equal("serial.log", settings.SerialDebugLog);
		Assert.Equal("rules.txt", settings.SerialValidateRules);
		Assert.Equal(offline, settings.SerialValidateOnly);
	}

	[Theory]
	[InlineData(null, "serial.log")]
	[InlineData("", "serial.log")]
	[InlineData("  ", "serial.log")]
	[InlineData("%DEFAULT%", "serial.log")]
	[InlineData("custom.log", "custom.log")]
	public void RulesResolveDefaultSerialDebugLog(string logPath, string expected)
	{
		var settings = new MosaSettings { SerialValidateRules = "rules.txt", SerialDebugLog = logPath };

		settings.ResolveDefaults();
		settings.ResolveFileAndPathSettings();

		Assert.Equal(expected, settings.SerialDebugLog);
	}

	[Fact]
	public void NoRulesDoesNotEnableSerialDebugLogging()
	{
		var settings = new MosaSettings();

		settings.ResolveDefaults();
		settings.ResolveFileAndPathSettings();

		Assert.Null(settings.SerialDebugLog);
	}

	[Fact]
	public void ExplicitDefaultEnablesSerialDebugLoggingWithoutRules()
	{
		var settings = new MosaSettings { SerialDebugLog = "%DEFAULT%" };

		settings.ResolveDefaults();
		settings.ResolveFileAndPathSettings();

		Assert.Equal("serial.log", settings.SerialDebugLog);
	}

	[Fact]
	public void HardwareDebuggerSerialPortCanBeSetFromCommandLineOrSettings()
	{
		var settings = new MosaSettings();

		settings.LoadArguments(new[] { "-serial", "COM3" });
		Assert.Equal("COM3", settings.HardwareDebuggerSerialPort);

		settings.LoadArguments(new[] { "-s", "HardwareDebugger.SerialPort=COM4" });
		Assert.Equal("COM4", settings.HardwareDebuggerSerialPort);
	}

	[Fact]
	public void HardwareDebuggerSerialPortCanBeLoadedFromSettingsFile()
	{
		var settingsFile = Path.GetTempFileName();

		try
		{
			File.WriteAllText(settingsFile, "HardwareDebugger.SerialPort: COM5");

			var settings = new MosaSettings();
			settings.LoadArguments(new[] { "-settings", settingsFile });

			Assert.Equal("COM5", settings.HardwareDebuggerSerialPort);
		}
		finally
		{
			File.Delete(settingsFile);
		}
	}

	[Fact]
	public void HardwareDebuggerTargetMacCanBeOverriddenBySettings()
	{
		var settings = new MosaSettings();
		settings.HardwareDebuggerTargetMac = "02:00:00:00:00:01";

		Assert.Equal("02:00:00:00:00:01", settings.HardwareDebuggerTargetMac);
	}

	[Fact]
	public void HardwareDebuggerTargetMacCanBeLoadedFromSettingsFile()
	{
		var settingsFile = Path.GetTempFileName();

		try
		{
			File.WriteAllText(settingsFile, "HardwareDebugger.TargetMac: 02:00:00:00:00:02");

			var settings = new MosaSettings();
			settings.LoadArguments(new[] { "-settings", settingsFile });

			Assert.Equal("02:00:00:00:00:02", settings.HardwareDebuggerTargetMac);
		}
		finally
		{
			File.Delete(settingsFile);
		}
	}

	[Fact]
	public void LoopStrengthReductionIsEnabledByDefaultAndCanBeOverridden()
	{
		var settings = new MosaSettings();
		Assert.True(settings.LoopStrengthReduction);
		settings.LoadArguments(new[] { "-loop-strength-reduction-off" });
		Assert.False(settings.LoopStrengthReduction);
		settings.SetDefaultSettings();
		Assert.True(settings.LoopStrengthReduction);
		settings.LoadArguments(new[] { "-loop-strength-reduction-off", "-loop-strength-reduction" });
		Assert.True(settings.LoopStrengthReduction);
	}

	[Fact]
	public void TwoPassCanBeDisabledAndReenabled()
	{
		var settings = new MosaSettings();
		Assert.True(settings.TwoPassOptimization);
		settings.LoadArguments(new[] { "-two-pass-off" });
		Assert.False(settings.TwoPassOptimization);
		settings.LoadArguments(new[] { "-two-pass" });
		Assert.True(settings.TwoPassOptimization);
	}

	[Theory]
	[InlineData("-o0", false)]
	[InlineData("-o1", false)]
	[InlineData("-o2", false)]
	[InlineData("-o3", false)]
	[InlineData("-o4", false)]
	[InlineData("-o5", false)]
	[InlineData("-o6", false)]
	[InlineData("-o7", true)]
	[InlineData("-o8", true)]
	[InlineData("-o9", true)]
	[InlineData("-oNone", false)]
	[InlineData("-oMax", true)]
	[InlineData("-oSize", false)]
	[InlineData("-oFast", false)]
	public void OptimizationPresetsSetLoopStrengthReduction(string preset, bool enabled)
	{
		var settings = new MosaSettings();
		settings.LoopStrengthReduction = !enabled;
		settings.LoadArguments(new[] { preset });
		Assert.Equal(enabled, settings.LoopStrengthReduction);
	}

	[Theory]
	[InlineData("-o6", "-loop-strength-reduction", true)]
	[InlineData("-o7", "-loop-strength-reduction-off", false)]
	[InlineData("-loop-strength-reduction", "-o6", false)]
	[InlineData("-loop-strength-reduction-off", "-o7", true)]
	public void LaterArgumentsOverrideLoopStrengthReduction(string first, string second, bool enabled)
	{
		var settings = new MosaSettings();
		settings.LoadArguments(new[] { first, second });
		Assert.Equal(enabled, settings.LoopStrengthReduction);
	}

	[Theory]
	[InlineData("-o0", "-o0")]
	[InlineData("-o1", "-o1")]
	[InlineData("-o2", "-o2")]
	[InlineData("-o3", "-o3")]
	[InlineData("-o4", "-o4")]
	[InlineData("-o5", "-o5")]
	[InlineData("-o6", "-o6")]
	[InlineData("-o7", "-o7")]
	[InlineData("-o8", "-o8")]
	[InlineData("-o9", "-o9")]
	[InlineData("-oMax", "-o9")]
	[InlineData("-oNone", "-oNone")]
	[InlineData("-oSize", "-oSize")]
	[InlineData("-oFast", "-oFast")]
	public void OptimizationLevelIdentifiesPresets(string argument, string expected)
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.LoadArguments(new[] { argument });

		Assert.Equal(expected, OptimizationLevel.GetDescription(settings));
	}

	[Theory]
	[InlineData("-o7", "-bittracker", "-o8")]
	[InlineData("-o7", "-two-pass", "Custom")]
	[InlineData("-o7", "-loop-strength-reduction-off", "Custom")]
	[InlineData("-o7", "-o3", "-o3")]
	public void OptimizationLevelReflectsEffectiveOverrides(string first, string second, string expected)
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.LoadArguments(new[] { first, second });

		Assert.Equal(expected, OptimizationLevel.GetDescription(settings));
	}

	[Fact]
	public void OptimizationLevelIncludesAdditionalInlineSettings()
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.LoadArguments(new[] { "-o9" });
		settings.InlineAggressiveMaximum++;
		Assert.Equal("Custom", OptimizationLevel.GetDescription(settings));

		settings.InlineAggressiveMaximum--;
		settings.LoadArguments(new[] { "-inline-exclude", "Example" });
		Assert.Equal("Custom", OptimizationLevel.GetDescription(settings));
	}

	[Fact]
	public void DefaultOptimizationSettingsAreCustom()
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		Assert.Equal("Custom", OptimizationLevel.GetDescription(settings));
	}

	[Theory]
	[InlineData("x64", 64, 256)]
	[InlineData("X64", 128, 256)]
	[InlineData("x64", 256, 256)]
	[InlineData("x64", 512, 512)]
	[InlineData("x86", 64, 64)]
	[InlineData("ARM32", 128, 128)]
	[InlineData("ARM64", 128, 128)]
	public void EmulatorMemoryUsesX64Minimum(string platform, int requested, int expected)
	{
		var settings = new MosaSettings { Platform = platform, EmulatorMemory = requested };
		Assert.Equal(requested, settings.EmulatorMemory);
		settings.AdjustSettings();
		Assert.Equal(expected, settings.EmulatorMemory);
	}

	[Fact]
	public void EmulatorMemoryDefaultsToX64Minimum()
	{
		var settings = new MosaSettings { Platform = "x64" };
		settings.AdjustSettings();
		Assert.Equal(256, settings.EmulatorMemory);
	}

	[Fact]
	public void X64CommandLineMemoryBelowMinimumIsRaised()
	{
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.LoadArguments(new[] { "-x64", "-memory", "128" });
		settings.NormalizeSettings();
		settings.ResolveDefaults();
		Assert.Equal(256, settings.EmulatorMemory);
	}

	[Fact]
	public void MicrovmDefaultsOnlyUnspecifiedGraphicsToNone()
	{
		var settings = new MosaSettings { EmulatorMachine = "microvm" };
		settings.NormalizeSettings();
		Assert.Equal("none", settings.EmulatorGraphics);

		settings = new MosaSettings { EmulatorMachine = "microvm", EmulatorGraphics = "std" };
		settings.NormalizeSettings();
		Assert.Equal("std", settings.EmulatorGraphics);
	}

	[Fact]
	public void GraphicsCommandLineSelectsNone()
	{
		var settings = new MosaSettings();
		settings.LoadArguments(new[] { "-graphics", "none" });
		Assert.Equal("none", settings.EmulatorGraphics);
	}

	[Fact]
	public void NormalizationPreservesUnspecifiedGraphicsButNormalizesExplicitValue()
	{
		var settings = new MosaSettings { Platform = "ARM32" };
		settings.NormalizeSettings();
		Assert.Null(settings.Settings.GetValue(Name.Emulator_Graphics));
		Assert.Equal("std", settings.EmulatorGraphics);

		settings = new MosaSettings { Platform = "ARM32", EmulatorGraphics = "STD" };
		settings.NormalizeSettings();
		Assert.Equal("std", settings.Settings.GetValue(Name.Emulator_Graphics));
	}
}
