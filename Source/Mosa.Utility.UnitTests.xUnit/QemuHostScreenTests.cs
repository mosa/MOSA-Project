// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework;
using Mosa.Utility.Configuration;
using Mosa.Utility.Launcher;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class QemuHostScreenTests
{
	[Theory]
	[InlineData(1920, 1200, false, 1536, 960)]
	[InlineData(3840, 2160, false, 3072, 1728)]
	[InlineData(1366, 768, false, 1092, 614)]
	[InlineData(1920, 1200, true, 1920, 1200)]
	public void HostScreenSizeUsesWindowedScaleOrFullResolution(int width, int height, bool fullScreen, int expectedWidth, int expectedHeight)
	{
		var method = typeof(Starter).GetMethod("GetQemuHostScreenSize", BindingFlags.Static | BindingFlags.NonPublic);
		var size = ((int Width, int Height))method.Invoke(null, [width, height, fullScreen]);

		Assert.Equal((expectedWidth, expectedHeight), size);
	}

	[Theory]
	[InlineData(true, "ui=gui", true)]
	[InlineData(false, "ui=gui", false)]
	[InlineData(true, "ui=console", false)]
	public void QemuFullscreenRequiresGuiMode(bool requested, string bootOptions, bool expected)
	{
		var messages = new List<string>();
		var settings = new MosaSettings { Emulator = "qemu", EmulatorDisplay = true, EmulatorFullScreen = requested, OSBootOptions = bootOptions };
		var starter = new Starter(settings, new CompilerHooks { NotifyStatus = messages.Add });

		using var process = starter.LaunchVM();

		Assert.NotNull(process);
		Assert.Equal(expected, process.StartInfo.Arguments.Contains(" -full-screen"));
		if (!OperatingSystem.IsMacOS())
			Assert.Contains(messages, message => message.Contains("Ctrl+Alt+G"));
	}

	[Fact]
	public void HeadlessQemuDoesNotEmitMouseInstructions()
	{
		var messages = new List<string>();
		var settings = new MosaSettings { Emulator = "qemu", EmulatorDisplay = false };
		var starter = new Starter(settings, new CompilerHooks { NotifyStatus = messages.Add });

		using var process = starter.LaunchVM();

		Assert.NotNull(process);
		Assert.Contains(" -display none", process.StartInfo.Arguments);
		Assert.DoesNotContain(messages, message => message.Contains("Ctrl+Alt+G"));
	}
}
