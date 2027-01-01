// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Windows;

public interface IConsoleView
{
	int Columns { get; }
	int VisibleRows { get; }
	int CursorColumn { get; }
	int CursorRow { get; }
	int Scrollback { get; }
	ulong ViewSequence { get; }
	ulong Revision { get; }
	ConsoleCell GetVisibleCell(int column, int row);
}
