// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.BareMetal.Nova.Graphical;
using Mosa.DeviceSystem.Keyboard;
using Mosa.Windows;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public sealed class StressTestAppTests : IDisposable
{
	public StressTestAppTests() => Platform.PerformanceCounterFrequency = 1;

	public void Dispose()
	{
		var app = new StressTestApp();
		app.Stop();
		foreach (var worker in Scheduler.RecyclableThreads)
			worker.Thread.Status = System.Threading.ThreadStatus.Terminated;
		app.Update();
		Scheduler.RecyclableThreads.Clear();
		Platform.PerformanceCounterFrequency = 0;
	}

	[Fact]
	public void StoppingAllWorkersTerminatesAndDefersRestartUntilRetired()
	{
		var app = new StressTestApp();
		app.KeyPressed(new Key { Character = 'a' });
		Assert.Equal(5, Scheduler.RecyclableThreads.Count);
		var original = Scheduler.RecyclableThreads.ToArray();

		app.KeyPressed(new Key { Character = 'o' });
		app.KeyPressed(new Key { Character = 'a' });
		app.Update();
		Assert.Equal(5, Scheduler.RecyclableThreads.Count);
		foreach (var worker in original)
		{
			worker.Start();
			worker.Thread.Status = System.Threading.ThreadStatus.Terminated;
		}

		app.Update();
		Assert.Equal(10, Scheduler.RecyclableThreads.Count);
		Assert.All(Scheduler.RecyclableThreads.Skip(5), worker => Assert.Equal(System.Threading.ThreadStatus.Running, worker.Thread.Status));
	}

	[Fact]
	public void ClosingStopsPausedWorkers()
	{
		var app = new StressTestApp();
		app.KeyPressed(new Key { Character = 'a' });
		app.KeyPressed(new Key { Character = '1' });
		app.Stop();

		foreach (var worker in Scheduler.RecyclableThreads)
			worker.Start();
	}

	[Fact]
	public void RandomCyclingIsUnavailableWithoutPerformanceCounter()
	{
		Platform.PerformanceCounterFrequency = 0;
		var app = new StressTestApp();

		app.KeyPressed(new Key { Character = 'r' });
		app.Update();

		Assert.False(app.RandomCycleEnabled);
	}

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

	[Fact]
	public void MandelbrotRowsProduceBoundedIterationsAndExpectedSetPoints()
	{
		var size = StressTestApp.MandelbrotSize;
		var buffer = new uint[size * size];
		for (var row = 0; row < size; row++)
			StressTestApp.GenerateMandelbrotRow(buffer, row);

		Assert.Equal(StressTestApp.MandelbrotIterations, (int)buffer[128 * size + 128]);
		Assert.Equal(StressTestApp.MandelbrotIterations, (int)buffer[128 * size]);
		Assert.True(buffer[0] < StressTestApp.MandelbrotIterations);
		Assert.True(buffer[128 * size + 224] < StressTestApp.MandelbrotIterations);
		Assert.All(buffer, value => Assert.InRange(value, 1u, (uint)StressTestApp.MandelbrotIterations));
		Assert.Equal(buffer[(64 * size)..(65 * size)], buffer[(192 * size)..(193 * size)]);
	}

	[Fact]
	public void MandelbrotPreviewsShowOnlyCompletedRows()
	{
		var values = new uint[StressTestApp.MandelbrotSize * StressTestApp.MandelbrotSize];
		values[0] = 2;
		values[2 * StressTestApp.MandelbrotSize] = 3;
		var surface = new Surface(96, 96, 96);
		StressTestApp.DrawMandelbrot(surface, values, 1, 0, 0);
		Assert.Equal(0xFF2020FFu, surface.GetPixel(0, 0));
		Assert.Equal(0xFF000000u, surface.GetPixel(0, 1));
		StressTestApp.DrawMandelbrot(surface, values, 3, 0, 0);
		Assert.Equal(0xFF3030FFu, surface.GetPixel(0, 1));
	}

	[Fact]
	public void StressTestNoLongerOpensImageWindows()
	{
		var app = new StressTestApp();
		app.Render(new Surface(288, 400, 288), new GlyphCache(new EmptyGlyphs()));
		Assert.False(app.Click(168, 4));
		Assert.False(app.Click(247, 27));
		Assert.False(app.Click(248, 4));
		Assert.False(app.Click(168, 28));
	}

	[Fact]
	public void MandelbrotImageScalesToWindowAndClipsAtSurfaceEdge()
	{
		var values = new uint[StressTestApp.MandelbrotSize * StressTestApp.MandelbrotSize];
		values[0] = 2;
		values[128 * StressTestApp.MandelbrotSize + 128] = 3;
		var surface = new Surface(150, 150, 150);
		StressTestApp.DrawMandelbrot(surface, values, 256, 10, 10, 256);
		Assert.Equal(0xFF2020FFu, surface.GetPixel(10, 10));
		Assert.Equal(0xFF3030FFu, surface.GetPixel(138, 138));
		StressTestApp.DrawMandelbrot(surface, values, 0, 10, 10, 256);
		Assert.Equal(0xFF000000u, surface.GetPixel(10, 10));
	}

	[Theory]
	[InlineData(-1, "--")]
	[InlineData(0, "0.0s")]
	[InlineData(1234, "123.4s")]
	public void FormatsMandelbrotUptime(int tenths, string expected)
	{
		Assert.Equal(expected, StressTestApp.FormatUptime(tenths));
	}

	[Fact]
	public void FifthWorkerCanDisableRandomCycling()
	{
		var app = new StressTestApp();
		app.KeyPressed(new Key { Character = 'r' });
		app.KeyPressed(new Key { Character = 'a' });
		app.KeyPressed(new Key { Character = '5' });
		Assert.False(app.RandomCycleEnabled);
		app.Stop();
	}

	private sealed class EmptyGlyphs : IGlyphSource
	{
		public byte GetRow(char character, int row) => 0;
	}
}
