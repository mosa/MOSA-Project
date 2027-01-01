// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Misc;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

internal static class DesktopArchitectureLabel
{
	internal const int Top = 4;
	internal const int Height = 53;
	internal const int Left = 8;

	internal static Window Create(PlatformArchitecture architecture)
	{
		var text = architecture switch
		{
			PlatformArchitecture.X86 => "x86",
			PlatformArchitecture.X64 => "x64",
			PlatformArchitecture.ARM32 => "ARM32",
			PlatformArchitecture.ARM64 => "ARM64",
			PlatformArchitecture.RISCV64 => "RISC-V 64",
			_ => "Unknown"
		};
		var font = InterArchitectureFont.Create(43, 400);
		var width = font.Measure(text);
		var window = new Window("Architecture", Left, Top, width, Height, acceptsInput: false);
		font.Draw(window.Client, text, 0, font.Ascent, 0x80606060, new Rectangle(0, 0, width, Height));
		return window;
	}
}
