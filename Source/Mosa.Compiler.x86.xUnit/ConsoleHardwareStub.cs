// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Kernel.BareMetal
{
	internal static class Platform
	{
		internal static readonly System.Text.StringBuilder Output = new();

		internal static void Reset()
		{
			Output.Clear();
			Intel.VGAConsole.Initialize();
			Intel.VGAText.Reset();
		}

		public static void ConsoleWrite(byte value)
		{
			Output.Append((char)value);
			Intel.VGAConsole.Write(value);
		}
	}
}

namespace Mosa.Kernel.BareMetal.Intel
{
	// Substitute only memory-mapped VGA and port I/O; the ANSI parser is production code.
	internal static class VGAText
	{
		internal static int Row { get; private set; }
		internal static int Column { get; private set; }
		internal static int ClearCount { get; private set; }

		internal static void Reset()
		{
			Row = 0;
			Column = 0;
			ClearCount = 0;
		}

		public static void Goto(int column, int row)
		{
			Column = column;
			Row = row;
		}

		public static void Clear()
		{
			ClearCount++;
			Goto(0, 0);
		}

		public static void Write(byte value) => Column++;
		public static void Backspace() => Column--;
		public static void Newline() { Row++; Column = 0; }
		public static void Formfeed() => Row++;
		public static void CarriageReturn() => Column = 0;
		public static void SetColor(byte color) { }
		public static void SetBackground(byte color) { }
	}
}
