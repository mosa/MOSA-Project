// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows;

/// <summary>Reusable visible-cell snapshot owned by one rendering thread.</summary>
public sealed class ConsoleSnapshot : IConsoleView
{
	private readonly ConsoleCell[] cells;
	internal bool Initialized { get; private set; }
	internal ConsoleBuffer Source { get; private set; }
	internal ulong SourceRevision { get; private set; }

	public int Columns { get; }
	public int VisibleRows { get; }
	public int CursorColumn { get; private set; }
	public int CursorRow { get; private set; }
	public int Scrollback { get; private set; }
	public int MaxScrollback { get; private set; }
	public ulong ViewSequence { get; private set; }
	public ulong Revision { get; private set; }

	public ConsoleSnapshot(int columns, int rows)
	{
		if (columns <= 0 || rows <= 0 || (long)columns * rows > int.MaxValue)
			throw new ArgumentOutOfRangeException();
		Columns = columns;
		VisibleRows = rows;
		cells = new ConsoleCell[columns * rows];
	}

	public ConsoleCell GetVisibleCell(int column, int row)
	{
		if (column < 0 || column >= Columns || row < 0 || row >= VisibleRows)
			throw new ArgumentOutOfRangeException();
		return cells[row * Columns + column];
	}

	internal void Capture(ConsoleBuffer buffer)
	{
		if (Columns != buffer.Columns || VisibleRows != buffer.VisibleRows)
			throw new ArgumentException("Snapshot dimensions do not match the console.", nameof(buffer));
		for (var row = 0; row < VisibleRows; row++)
			for (var column = 0; column < Columns; column++)
				cells[row * Columns + column] = buffer.GetVisibleCell(column, row);
		CursorColumn = buffer.CursorColumn;
		CursorRow = buffer.CursorRow;
		Scrollback = buffer.Scrollback;
		MaxScrollback = Math.Max(0, buffer.RowCount - VisibleRows);
		ViewSequence = buffer.ViewSequence;
		Source = buffer;
		SourceRevision = buffer.Revision;
		Revision++;
		Initialized = true;
	}
}
