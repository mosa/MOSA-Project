// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;
using Mosa.Kernel.BareMetal.Intel;
using Xunit;

namespace Mosa.Compiler.x86.xUnit;

public class ConsolePositionTests
{
	[Theory]
	[InlineData(0u, 0u, "\u001b[1;1H")]
	[InlineData(3u, 17u, "\u001b[4;18H")]
	[InlineData(24u, 79u, "\u001b[25;80H")]
	public void ZeroBasedPositionRoundTripsThroughAnsi(uint row, uint column, string sequence)
	{
		Platform.Reset();

		ScreenConsole.Goto(row, column);

		Assert.Equal(sequence, Platform.Output.ToString());
		Assert.Equal((int)row, VGAText.Row);
		Assert.Equal((int)column, VGAText.Column);
	}

	[Theory]
	[InlineData("\u001b[H", 0, 0)]
	[InlineData("\u001b[0;0H", 0, 0)]
	[InlineData("\u001b[1;1H", 0, 0)]
	[InlineData("\u001b[;18H", 0, 17)]
	[InlineData("\u001b[4;H", 3, 0)]
	[InlineData("\u001b[4H", 3, 0)]
	[InlineData("\u001b[25;80H", 24, 79)]
	public void VgaDecodesAnsiRowColumnAndDefaultOne(string sequence, int row, int column)
	{
		Platform.Reset();
		VGAText.Goto(10, 10);

		VGAConsole.Write(sequence);

		Assert.Equal(row, VGAText.Row);
		Assert.Equal(column, VGAText.Column);
	}

	[Fact]
	public void ClearAndHomeLeaveVgaAtOrigin()
	{
		Platform.Reset();
		VGAText.Goto(17, 3);

		ScreenConsole.ClearScreen();

		Assert.Equal("\u001b[2J\u001b[1;1H", Platform.Output.ToString());
		Assert.Equal(1, VGAText.ClearCount);
		Assert.Equal(0, VGAText.Row);
		Assert.Equal(0, VGAText.Column);
	}
}
