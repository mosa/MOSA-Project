// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Windows;

/// <summary>Renders changed cells from a console buffer into an independent client surface.</summary>
public sealed class ConsoleRenderer
{
	private readonly GlyphCache glyphs;
	private readonly ConsoleCell[] previous;
	private readonly bool[] previousCursor;
	private readonly int columns;
	private readonly int rows;
	private bool initialized;
	private ulong previousView;
	private ulong previousRevision;
	private bool lastCursorVisible;
	private IConsoleView previousBuffer;
	private Surface previousTarget;

	public ulong GlyphsRasterized { get; private set; }
	public ulong PixelsCopied { get; private set; }

	public ConsoleRenderer(int columns, int rows, GlyphCache glyphs)
	{
		if (columns <= 0 || rows <= 0 || (long)columns * rows > int.MaxValue)
			throw new ArgumentOutOfRangeException();
		this.glyphs = glyphs ?? throw new ArgumentNullException(nameof(glyphs));
		this.columns = columns;
		this.rows = rows;
		previous = new ConsoleCell[columns * rows];
		previousCursor = new bool[columns * rows];
	}

	public void Invalidate() => initialized = false;

	/// <summary>Returns the bounding rectangle of pixels changed, or an empty rectangle.</summary>
	public Rectangle Render(IConsoleView buffer, Surface target, bool cursorVisible)
	{
		if (buffer == null)
			throw new ArgumentNullException(nameof(buffer));
		if (target == null)
			throw new ArgumentNullException(nameof(target));
		if (buffer.Columns != columns || buffer.VisibleRows != rows || (long)columns * 8 > target.Width || (long)rows * 16 > target.Height)
			throw new ArgumentException("Console dimensions do not match the renderer or surface.");

		if (initialized && previousBuffer == buffer && previousTarget == target && previousRevision == buffer.Revision && lastCursorVisible == cursorVisible)
			return new Rectangle(0, 0, 0, 0);
		if (previousBuffer != buffer || previousTarget != target)
			initialized = false;
		var full = !initialized;
		var top = rows;
		var bottom = -1;
		var left = columns;
		var right = -1;
		if (initialized && buffer.ViewSequence != previousView)
		{
			if (buffer.ViewSequence > previousView && buffer.ViewSequence - previousView < (ulong)rows)
			{
				var lines = (int)(buffer.ViewSequence - previousView);
				target.Copy(0, lines * 16, 0, 0, columns * 8, (rows - lines) * 16);
				PixelsCopied += (ulong)columns * 8 * (uint)(rows - lines) * 16;
				for (var i = 0; i < (rows - lines) * columns; i++)
				{
					previous[i] = previous[i + lines * columns];
					previousCursor[i] = previousCursor[i + lines * columns];
				}
				for (var i = (rows - lines) * columns; i < previous.Length; i++)
					previous[i] = new ConsoleCell('\0', 0, 0);
				top = 0;
				bottom = rows - 1;
				left = 0;
				right = columns - 1;
			}
			else
				full = true;
		}

		for (var row = 0; row < rows; row++)
		{
			for (var column = 0; column < columns; column++)
			{
				var index = row * columns + column;
				var cell = buffer.GetVisibleCell(column, row);
				var cursor = cursorVisible && buffer.Scrollback == 0 && row == buffer.CursorRow
					&& column == Math.Min(buffer.CursorColumn, columns - 1);
				if (!full && previous[index].Character == cell.Character && previous[index].Foreground == cell.Foreground
					&& previous[index].Background == cell.Background && previousCursor[index] == cursor)
					continue;
				DrawCell(target, column, row, cell, cursor);
				previous[index] = cell;
				previousCursor[index] = cursor;
				top = Math.Min(top, row);
				bottom = Math.Max(bottom, row);
				left = Math.Min(left, column);
				right = Math.Max(right, column);
			}
		}
		initialized = true;
		previousView = buffer.ViewSequence;
		previousRevision = buffer.Revision;
		lastCursorVisible = cursorVisible;
		previousBuffer = buffer;
		previousTarget = target;
		return bottom < top ? new Rectangle(0, 0, 0, 0)
			: new Rectangle(left * 8, top * 16, (right - left + 1) * 8, (bottom - top + 1) * 16);
	}

	private void DrawCell(Surface target, int column, int row, ConsoleCell cell, bool cursor)
	{
		GlyphsRasterized++;
		var foreground = cursor ? cell.Background : cell.Foreground;
		var background = cursor ? cell.Foreground : cell.Background;
		for (var y = 0; y < 16; y++)
		{
			var bits = glyphs.GetRow(cell.Character, y);
			for (var x = 0; x < 8; x++)
				target.SetPixel(column * 8 + x, row * 16 + y, (bits & (0x80 >> x)) == 0 ? background : foreground);
		}
	}
}
