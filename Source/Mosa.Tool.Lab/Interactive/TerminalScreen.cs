// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.InteropServices;
using System.Text;

namespace Mosa.Tool.Lab;

// The terminal in full-screen mode; disposing puts it back.
internal sealed class TerminalScreen : IDisposable
{
	private const int StandardOutput = -11;
	private const uint ProcessedOutput = 0x0001;
	private const uint VirtualTerminalProcessing = 0x0004;

	private readonly Encoding encoding;
	private readonly bool controlC;
	private readonly uint? outputMode;
	private string[] drawn = Array.Empty<string>();
	private int restored;

	public TerminalScreen()
	{
		encoding = Console.OutputEncoding;
		controlC = Console.TreatControlCAsInput;

		if (OperatingSystem.IsWindows() && NativeMethods.GetConsoleMode(NativeMethods.GetStdHandle(StandardOutput), out var mode))
			outputMode = mode;

		AppDomain.CurrentDomain.ProcessExit += OnProcessExit;

		Console.OutputEncoding = Encoding.UTF8;

		if (outputMode != null)
			NativeMethods.SetConsoleMode(NativeMethods.GetStdHandle(StandardOutput), outputMode.Value | ProcessedOutput | VirtualTerminalProcessing);

		// Shift+Q is the only way out.
		Console.TreatControlCAsInput = true;

		// Alternate screen, hidden cursor, no line wrap.
		Console.Write("\u001b[?1049h\u001b[?25l\u001b[?7l\u001b[2J");
	}

	// Forget what is on screen, as after a resize.
	public void Invalidate()
	{
		drawn = Array.Empty<string>();
		Console.Write("\u001b[2J");
	}

	public void Draw(IReadOnlyList<ScreenLine> lines)
	{
		if (drawn.Length != lines.Count)
			Array.Resize(ref drawn, lines.Count);

		var output = new StringBuilder();

		for (var i = 0; i < lines.Count; i++)
		{
			var text = Encode(lines[i]);

			if (drawn[i] == text)
				continue;

			drawn[i] = text;
			output.Append("\u001b[").Append(i + 1).Append(";1H\u001b[0m\u001b[2K").Append(text);
		}

		if (output.Length != 0)
			Console.Write(output.Append("\u001b[0m").ToString());
	}

	private static string Encode(ScreenLine line)
	{
		var builder = new StringBuilder();

		if (line.Reverse)
			builder.Append("\u001b[7m");

		if (line.Bold)
			builder.Append("\u001b[1m");

		foreach (var span in line.Spans)
		{
			var color = span.Color switch
			{
				ScreenColor.Green => 32,
				ScreenColor.Dim => 90,
				ScreenColor.Yellow => 33,
				ScreenColor.Cyan => 36,
				ScreenColor.Blue => 34,
				ScreenColor.Magenta => 35,
				ScreenColor.Red => 31,
				_ => 39,
			};

			builder.Append("\u001b[").Append(color).Append('m');
			builder.Append(span.Bright ? "\u001b[1m" : line.Bold ? "\u001b[1m" : "\u001b[22m");
			builder.Append(span.Text);
		}

		return builder.ToString();
	}

	private void OnProcessExit(object sender, EventArgs e) => Restore();

	private void Restore()
	{
		if (Interlocked.Exchange(ref restored, 1) != 0)
			return;

		Console.Write("\u001b[0m\u001b[?7h\u001b[?25h\u001b[?1049l");
		Console.TreatControlCAsInput = controlC;

		if (outputMode != null)
			NativeMethods.SetConsoleMode(NativeMethods.GetStdHandle(StandardOutput), outputMode.Value);

		Console.OutputEncoding = encoding;
	}

	public void Dispose()
	{
		AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
		Restore();
	}
}

internal static class NativeMethods
{
	[DllImport("kernel32.dll")]
	public static extern IntPtr GetStdHandle(int handle);

	[DllImport("kernel32.dll")]
	public static extern bool GetConsoleMode(IntPtr handle, out uint mode);

	[DllImport("kernel32.dll")]
	public static extern bool SetConsoleMode(IntPtr handle, uint mode);
}
