// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Kernel.BareMetal;
using Mosa.Windows;

namespace Mosa.BareMetal.Nova.Graphical;

/// <summary>Renders into a private surface and hands completed images to the desktop thread.</summary>
internal static class WallpaperWorker
{
	private static Surface surface;
	private static int state;
	private static int progress;
	private static int requestedWidth;
	private static int requestedHeight;
	private static bool progressive;

	internal static int Progress => Interlocked.CompareExchange(ref progress, 0, 0);

	internal static ulong? CreationTenths { get; private set; }

	internal static void Start() => Scheduler.CreateThread(Run, "Wallpaper renderer", SchedulerPriority.Low);

	internal static bool Request(int width, int height, bool showStages)
	{
		if (Interlocked.CompareExchange(ref state, 0, 0) != 0)
			return false;
		requestedWidth = width;
		requestedHeight = height;
		progressive = showStages;
		Interlocked.Exchange(ref progress, 0);
		Interlocked.Exchange(ref state, 1);
		return true;
	}

	internal static Surface TakeUpdate(out bool finished)
	{
		var current = Interlocked.CompareExchange(ref state, 0, 0);
		finished = current == 2;
		return current == 2 || current == 3 ? surface : null;
	}

	internal static void ReleaseUpdate(bool finished)
	{
		if (finished)
			surface = null;
		Interlocked.Exchange(ref state, finished ? 0 : 1);
	}

	private static void Run()
	{
		for (;;)
		{
			if (Interlocked.CompareExchange(ref state, 0, 0) != 1)
			{
				Scheduler.IdleForStatistics();
				continue;
			}
			var timed = Platform.TryGetUptime(out var started);
			surface = new Surface(requestedWidth, requestedHeight, requestedWidth);
			var bands = System.Math.Max(8, System.Math.Min(16, Scheduler.ProcessorSlotCount) * 2);
			MosaWallpaperRenderer.Render(surface, ReportProgress, RenderBands, bands);
			CreationTenths = Platform.TryGetUptime(out var finished) && timed && finished >= started ? finished - started : null;
			Interlocked.Exchange(ref state, 2);
		}
	}

	private static void RenderBands(int start, int end, System.Action<int> action) => Scheduler.ParallelFor(start, end, action, "Wallpaper");

	private static void ReportProgress(int completed)
	{
		Interlocked.Exchange(ref progress, completed);
		if (!progressive || (completed < 5 || completed > 9) && completed != 16 && completed != 23 && completed != 30)
			return;
		// All parallel bands have joined; the desktop can safely read until it releases this update.
		Interlocked.Exchange(ref state, 3);
		while (Interlocked.CompareExchange(ref state, 0, 0) == 3)
			Scheduler.IdleForStatistics();
	}
}
