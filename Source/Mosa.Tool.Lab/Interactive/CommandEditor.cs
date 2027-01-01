// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Tool.Lab;

// The executed-command history, kept per user in a file beside the client.
internal sealed class CommandHistory
{
	private const int Capacity = 1000;

	private readonly string path;
	private readonly List<string> entries = new List<string>();

	public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, $"lab-history.{Environment.UserName}.txt");

	// A null path keeps the history in memory only.
	public CommandHistory(string path = null)
	{
		this.path = path;

		if (path == null)
			return;

		try
		{
			if (File.Exists(path))
				entries.AddRange(File.ReadAllLines(path).Where(line => line.Length > 0).TakeLast(Capacity));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// History is a convenience; the console runs without it.
		}
	}

	public int Count => entries.Count;

	public string this[int index] => entries[index];

	public void Add(string line)
	{
		entries.Add(line);

		if (entries.Count > Capacity)
			entries.RemoveAt(0);

		if (path == null)
			return;

		try
		{
			File.WriteAllLines(path, entries);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
		}
	}
}

// The `/` command line: line editing plus history recall.
internal sealed class CommandEditor
{
	private readonly CommandHistory history;
	private string draft = "";
	private int index;

	public CommandEditor(CommandHistory history) => this.history = history;

	public bool IsOpen { get; private set; }

	public string Text { get; private set; } = "";

	public int Cursor { get; private set; }

	public void Open()
	{
		IsOpen = true;
		index = history.Count;
		draft = "";
		Set("");
	}

	public void Close()
	{
		IsOpen = false;
		Set("");
	}

	// Closes the line and returns the command to send, or null when it is blank.
	public string Execute()
	{
		var line = Text;
		Close();

		if (string.IsNullOrWhiteSpace(line))
			return null;

		history.Add(line);
		return line;
	}

	public void Insert(char c)
	{
		Text = Text.Insert(Cursor, c.ToString());
		Cursor++;
	}

	public void Backspace()
	{
		if (Cursor == 0)
			return;

		Text = Text.Remove(Cursor - 1, 1);
		Cursor--;
	}

	public void Delete()
	{
		if (Cursor < Text.Length)
			Text = Text.Remove(Cursor, 1);
	}

	public void Left() => Cursor = Math.Max(0, Cursor - 1);

	public void Right() => Cursor = Math.Min(Text.Length, Cursor + 1);

	public void Home() => Cursor = 0;

	public void End() => Cursor = Text.Length;

	public void Previous()
	{
		if (index == 0)
			return;

		if (index == history.Count)
			draft = Text;

		Set(history[--index]);
	}

	public void Next()
	{
		if (index >= history.Count)
			return;

		index++;
		Set(index == history.Count ? draft : history[index]);
	}

	private void Set(string text)
	{
		Text = text;
		Cursor = text.Length;
	}
}
