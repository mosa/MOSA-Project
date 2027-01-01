// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;

namespace Mosa.Tool.Lab;

// One device's serial text: lines, plus the follow/pause state of the view on it.
internal sealed class Scrollback
{
	internal const int Capacity = 100_000;

	private readonly List<StringBuilder> lines = new List<StringBuilder>();
	private bool openLine;

	// Index of the bottom visible line while paused; -1 while following.
	private int bottom = -1;

	public string Run { get; private set; }

	public int Count => lines.Count;

	public bool Following => bottom < 0;

	public int NewLines { get; private set; }

	public int Bottom => Following ? lines.Count - 1 : bottom;

	public string this[int index] => lines[index].ToString();

	public void Append(string run, string text)
	{
		// A new run's output replaces the previous run's.
		if (run != null && Run != null && run != Run)
			Clear();

		Run = run ?? Run;

		foreach (var c in text)
		{
			if (c == '\r')
				continue;

			if (!openLine)
				AddLine();

			if (c == '\n')
				openLine = false;
			else if (c == '\t')
				lines[^1].Append(' ', 8 - lines[^1].Length % 8);
			else if (char.IsControl(c))
				lines[^1].Append($"\\x{(int)c:X2}");
			else
				lines[^1].Append(c);
		}
	}

	public void Replace(string run, string text)
	{
		Clear();
		Append(run, text);
	}

	public void Clear()
	{
		lines.Clear();
		openLine = false;
		Run = null;
		Resume();
	}

	// Negative scrolls toward older output; page is the visible height.
	public void Scroll(int delta, int page)
	{
		var top = Math.Min(Math.Max(page, 1), lines.Count) - 1;
		var target = Math.Max(top, Bottom + delta);

		if (target >= lines.Count - 1)
		{
			Resume();
			return;
		}

		bottom = target;
	}

	public void Home(int page) => Scroll(-lines.Count, page);

	public void Resume()
	{
		bottom = -1;
		NewLines = 0;
	}

	private void AddLine()
	{
		lines.Add(new StringBuilder());
		openLine = true;

		if (!Following)
			NewLines++;

		if (lines.Count > Capacity)
		{
			lines.RemoveAt(0);

			if (bottom > 0)
				bottom--;
		}
	}
}
