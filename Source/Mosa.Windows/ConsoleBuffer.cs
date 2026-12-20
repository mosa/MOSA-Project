// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows;

/// <summary>Bounded logical rows. Access must be serialized by the caller.</summary>
public sealed class ConsoleBuffer : IConsoleView
{
	private readonly ConsoleCell[] cells;
	private int firstRow;
	private int rowCount;
	private int cursorColumn;
	private int cursorRow;
	private int scrollback;
	private ulong firstSequence;
	private ulong revision;
	private uint foreground;
	private uint background;

	public int Columns { get; }
	public int VisibleRows { get; }
	public int Capacity { get; }
	public int RowCount => rowCount;
	public int CursorColumn => cursorColumn;
	public int Scrollback => scrollback;
	public int ViewStart => Math.Max(0, rowCount - VisibleRows - scrollback);
	public ulong ViewSequence => firstSequence + (uint)ViewStart;
	public ulong Revision => revision;
	public int CursorRow => cursorRow - ViewStart;

	public ConsoleBuffer(int columns, int visibleRows, int capacity, uint foreground, uint background)
	{
		if (columns <= 0 || visibleRows <= 0 || capacity < visibleRows || (long)columns * capacity > int.MaxValue)
			throw new ArgumentOutOfRangeException();
		Columns = columns;
		VisibleRows = visibleRows;
		Capacity = capacity;
		this.foreground = foreground;
		this.background = background;
		cells = new ConsoleCell[columns * capacity];
		rowCount = 1;
		ClearRow(0);
	}

	public void SetColors(uint foreground, uint background)
	{
		this.foreground = foreground;
		this.background = background;
		revision++;
	}

	public void Clear()
	{
		firstSequence += (uint)rowCount;
		firstRow = 0;
		rowCount = 1;
		cursorColumn = 0;
		cursorRow = 0;
		scrollback = 0;
		ClearRow(0);
		revision++;
	}

	/// <summary>Returns a resized buffer, retaining the newest rows without reflowing them.</summary>
	public ConsoleBuffer Resize(int columns, int visibleRows, int capacity)
	{
		var result = new ConsoleBuffer(columns, visibleRows, capacity, foreground, background);
		var retained = Math.Min(rowCount, capacity);
		var skipped = rowCount - retained;
		result.rowCount = retained;
		result.firstSequence = firstSequence + (uint)skipped;
		result.cursorColumn = Math.Min(cursorColumn, columns);
		result.cursorRow = Math.Max(0, cursorRow - skipped);
		result.scrollback = Math.Min(scrollback, Math.Max(0, retained - visibleRows));
		for (var row = 0; row < retained; row++)
		{
			result.ClearRow(row);
			var source = PhysicalRow(skipped + row) * Columns;
			var destination = row * columns;
			for (var column = 0; column < Math.Min(Columns, columns); column++)
				result.cells[destination + column] = cells[source + column];
		}
		return result;
	}

	public void SetScrollback(int rows)
	{
		if (rows < 0)
			throw new ArgumentOutOfRangeException(nameof(rows));
		var value = Math.Min(rows, Math.Max(0, rowCount - VisibleRows));
		if (scrollback != value)
		{
			scrollback = value;
			revision++;
		}
	}

	/// <summary>Positions the cursor in the live viewport, independently of scrollback.</summary>
	public void SetCursorPosition(int column, int row)
	{
		if (column < 0 || column >= Columns || row < 0 || row >= VisibleRows)
			throw new ArgumentOutOfRangeException();
		var target = Math.Max(0, rowCount - VisibleRows) + row;
		while (rowCount <= target)
		{
			ClearRow(PhysicalRow(rowCount));
			rowCount++;
		}
		cursorColumn = column;
		cursorRow = target;
		revision++;
	}

	/// <summary>Clears the live viewport while retaining earlier scrollback rows.</summary>
	public void ClearVisible()
	{
		var start = Math.Max(0, rowCount - VisibleRows);
		for (var row = start; row < rowCount; row++)
			ClearRow(PhysicalRow(row));
		revision++;
	}

	public ConsoleCell GetVisibleCell(int column, int row)
	{
		if (column < 0 || column >= Columns || row < 0 || row >= VisibleRows)
			throw new ArgumentOutOfRangeException();
		var logicalRow = ViewStart + row;
		if (logicalRow >= rowCount)
			return new ConsoleCell(' ', foreground, background);
		return cells[PhysicalRow(logicalRow) * Columns + column];
	}

	public void Write(char character)
	{
		revision++;
		switch (character)
		{
			case '\n':
				NewLine();
				return;
			case '\r':
				cursorColumn = 0;
				return;
			case '\b':
				if (cursorColumn > 0)
					cursorColumn--;
				return;
			case '\t':
				var spaces = 4 - cursorColumn % 4;
				for (var i = 0; i < spaces; i++)
					WritePrintable(' ');
				return;
			case '\f':
				ClearVisible();
				SetCursorPosition(0, 0);
				return;
			default:
				if (character >= ' ')
					WritePrintable(character);
				return;
		}
	}

	public void Write(string text)
	{
		if (text == null)
			throw new ArgumentNullException(nameof(text));
		for (var i = 0; i < text.Length; i++)
			Write(text[i]);
	}

	private void WritePrintable(char character)
	{
		if (cursorColumn == Columns)
			NewLine();
		cells[PhysicalRow(cursorRow) * Columns + cursorColumn] = new ConsoleCell(character, foreground, background);
		cursorColumn++;
	}

	private void NewLine()
	{
		cursorColumn = 0;
		if (cursorRow + 1 < rowCount)
		{
			cursorRow++;
			return;
		}
		if (scrollback != 0)
			scrollback++;
		if (rowCount == Capacity)
		{
			firstRow = (firstRow + 1) % Capacity;
			firstSequence++;
		}
		else
			rowCount++;
		cursorRow = rowCount - 1;
		scrollback = Math.Min(scrollback, Math.Max(0, rowCount - VisibleRows));
		ClearRow(PhysicalRow(rowCount - 1));
	}

	private int PhysicalRow(int logicalRow) => (int)(((long)firstRow + logicalRow) % Capacity);

	private void ClearRow(int row)
	{
		var empty = new ConsoleCell(' ', foreground, background);
		var start = row * Columns;
		for (var column = 0; column < Columns; column++)
			cells[start + column] = empty;
	}
}
