// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova.Graphical;
using Mosa.DeviceSystem.Keyboard;
using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class StressTestAppTests
{
	[Fact]
	public void AllOffButtonAndShortcutDisableRandomCycling()
	{
		var app = new StressTestApp();
		app.Render(new Surface(400, 300, 400), new GlyphCache(new EmptyGlyphs()));
		app.KeyPressed(new Key { Character = 'r' });
		Assert.True(app.RandomCycleEnabled);
		app.Click(90, 40);
		Assert.False(app.RandomCycleEnabled);
		app.KeyPressed(new Key { Character = 'r' });
		Assert.True(app.RandomCycleEnabled);
		app.KeyPressed(new Key { Character = 'o' });
		Assert.False(app.RandomCycleEnabled);
		app.Update();
		Assert.False(app.RandomCycleEnabled);
	}

	[Fact]
	public void TurningAnIndividualWorkerOffOrClosingDisablesRandomCycling()
	{
		var app = new StressTestApp();
		app.KeyPressed(new Key { Character = 'r' });
		app.KeyPressed(new Key { Character = 'a' });
		Assert.True(app.RandomCycleEnabled);
		app.KeyPressed(new Key { Character = '1' });
		Assert.False(app.RandomCycleEnabled);
		app.KeyPressed(new Key { Character = 'r' });
		app.Stop();
		Assert.False(app.RandomCycleEnabled);
	}

	private sealed class EmptyGlyphs : IGlyphSource
	{
		public byte GetRow(char character, int row) => 0;
	}
}
