// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Windows;

/// <summary>Serializes producers and snapshots; rendering occurs outside the lock.</summary>
public sealed class ConsoleSession
{
	private readonly object sync = new object();
	private ConsoleBuffer buffer;
	private readonly ConsoleParser parser;

	public ConsoleSession(int columns, int visibleRows, int capacity, uint foreground, uint background)
	{
		buffer = new ConsoleBuffer(columns, visibleRows, capacity, foreground, background);
		parser = new ConsoleParser(buffer, foreground, background);
	}

	public bool Write(string text)
	{
		lock (sync)
			return parser.Write(text);
	}

	public bool Write(char character)
	{
		lock (sync)
			return parser.Write(character);
	}

	/// <summary>Writes a legacy byte-oriented console string as one synchronized batch.</summary>
	public bool WriteBytes(string text)
	{
		if (text == null)
			throw new System.ArgumentNullException(nameof(text));
		lock (sync)
		{
			var valid = true;
			for (var i = 0; i < text.Length; i++)
				if (!parser.Write((char)(byte)text[i]))
					valid = false;
			return valid;
		}
	}

	public void Clear()
	{
		lock (sync)
			buffer.Clear();
	}

	public void Resize(int columns, int visibleRows, int capacity)
	{
		lock (sync)
		{
			var replacement = buffer.Resize(columns, visibleRows, capacity);
			parser.SetBuffer(replacement);
			buffer = replacement;
		}
	}

	public void SetScrollback(int rows)
	{
		lock (sync)
			buffer.SetScrollback(rows);
	}

	public void ScrollBy(int rows)
	{
		lock (sync)
		{
			var position = (long)buffer.Scrollback + rows;
			buffer.SetScrollback((int)System.Math.Max(0, System.Math.Min(int.MaxValue, position)));
		}
	}

	/// <summary>The caller must not capture into a snapshot while rendering that snapshot.</summary>
	public bool Capture(ConsoleSnapshot snapshot)
	{
		if (snapshot == null)
			throw new System.ArgumentNullException(nameof(snapshot));
		lock (sync)
		{
			if (snapshot.Initialized && snapshot.Source == buffer && snapshot.SourceRevision == buffer.Revision)
				return false;
			snapshot.Capture(buffer);
			return true;
		}
	}
}
