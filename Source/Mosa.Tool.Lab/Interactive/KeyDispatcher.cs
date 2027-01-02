// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Lab;

namespace Mosa.Tool.Lab;

internal enum ConsoleActionKind
{ None, Quit, Send, Refresh, Clone }

// What a key asks of the outside world; screen-only effects are already applied to the model.
internal sealed record ConsoleAction(ConsoleActionKind Kind, string Command = null)
{
	public static readonly ConsoleAction None = new ConsoleAction(ConsoleActionKind.None);
}

internal sealed class KeyDispatcher
{
	private readonly ConsoleModel model;
	private readonly Dictionary<string, string> lastRuns = new Dictionary<string, string>(StringComparer.Ordinal);

	public KeyDispatcher(ConsoleModel model) => this.model = model;

	// Remembers the operator's run line on a device, for `r` to repeat.
	public void RememberRun(string device, string line)
	{
		var tokens = Channel.Split(line);

		if (!tokens.Any(token => token.StartsWith("device=", StringComparison.Ordinal)))
			line = $"{line} device={Channel.Quote(device)}";
		else if (tokens.Any(token => token.StartsWith("device=(", StringComparison.Ordinal)))
			return;

		lastRuns[device] = line;
	}

	public ConsoleAction Dispatch(ConsoleKeyInfo key)
	{
		if (model.Editor.IsOpen)
			return DispatchCommandLine(key);

		if (key.KeyChar == 'Q' && key.Modifiers.HasFlag(ConsoleModifiers.Shift))
			return new ConsoleAction(ConsoleActionKind.Quit);

		if (key.KeyChar == '/')
		{
			model.Editor.Open();
			return ConsoleAction.None;
		}

		if (key.KeyChar == '?')
			return new ConsoleAction(ConsoleActionKind.Send, "help");

		if (key.Key == ConsoleKey.Tab)
		{
			model.Focus = model.Focus == PaneFocus.Devices ? PaneFocus.Serial : PaneFocus.Devices;
			return ConsoleAction.None;
		}

		if (model.Focus == PaneFocus.Serial)
		{
			ScrollSerial(key.Key);
			return ConsoleAction.None;
		}

		switch (key.Key)
		{
			case ConsoleKey.UpArrow: model.MoveSelection(-1); return ConsoleAction.None;
			case ConsoleKey.DownArrow: model.MoveSelection(1); return ConsoleAction.None;
			case ConsoleKey.PageUp: model.MoveSelection(-model.DevicePage); return ConsoleAction.None;
			case ConsoleKey.PageDown: model.MoveSelection(model.DevicePage); return ConsoleAction.None;
			case ConsoleKey.Home: model.MoveSelection(int.MinValue); return ConsoleAction.None;
			case ConsoleKey.End: model.MoveSelection(int.MaxValue); return ConsoleAction.None;
			case ConsoleKey.LeftArrow: model.CycleFilter(-1); return ConsoleAction.None;
			case ConsoleKey.RightArrow: model.CycleFilter(1); return ConsoleAction.None;
		}

		return DispatchCommandKey(key.KeyChar);
	}

	private ConsoleAction DispatchCommandKey(char key)
	{
		if (key == 's')
			return new ConsoleAction(ConsoleActionKind.Refresh);

		if (key is not ('o' or 'f' or 'y' or 'c' or 'w' or 'd' or 'b' or 'x' or 'r' or 'a'))
			return ConsoleAction.None;

		var selected = model.Selected;

		if (selected == null)
		{
			model.AddLog($"no device selected; '{key}' did nothing", ScreenColor.Yellow);
			return ConsoleAction.None;
		}

		// Every command names its device: a bare `shutdown` would stop the lab.
		var device = "device=" + Channel.Quote(selected.Name);

		// The session derives the clone's name when it sends the command.
		if (key == 'c')
			return new ConsoleAction(ConsoleActionKind.Clone, selected.Name);

		var command = key switch
		{
			'o' => $"power {device} on",
			'f' => $"power {device} off",
			'y' => $"power {device} cycle",
			'w' => $"wake {device}",
			'd' => $"shutdown {device}",
			'b' => $"reboot {device}",
			'x' => $"reset {device}",
			'a' => $"abort {device}",
			_ => lastRuns.TryGetValue(selected.Name, out var last) ? last : $"run {device}",
		};

		return new ConsoleAction(ConsoleActionKind.Send, command);
	}

	private void ScrollSerial(ConsoleKey key)
	{
		var serial = model.Serial;

		if (serial == null)
			return;

		var page = model.SerialPage;

		switch (key)
		{
			case ConsoleKey.UpArrow: serial.Scroll(-1, page); break;
			case ConsoleKey.DownArrow: serial.Scroll(1, page); break;
			case ConsoleKey.PageUp: serial.Scroll(-page, page); break;
			case ConsoleKey.PageDown: serial.Scroll(page, page); break;
			case ConsoleKey.Home: serial.Home(page); break;
			case ConsoleKey.End: serial.Resume(); break;
		}
	}

	private ConsoleAction DispatchCommandLine(ConsoleKeyInfo key)
	{
		var editor = model.Editor;

		switch (key.Key)
		{
			case ConsoleKey.Enter:
				var line = editor.Execute();
				return line == null ? ConsoleAction.None : new ConsoleAction(ConsoleActionKind.Send, line);

			case ConsoleKey.Escape: editor.Close(); break;
			case ConsoleKey.Backspace: editor.Backspace(); break;
			case ConsoleKey.Delete: editor.Delete(); break;
			case ConsoleKey.LeftArrow: editor.Left(); break;
			case ConsoleKey.RightArrow: editor.Right(); break;
			case ConsoleKey.Home: editor.Home(); break;
			case ConsoleKey.End: editor.End(); break;
			case ConsoleKey.UpArrow: editor.Previous(); break;
			case ConsoleKey.DownArrow: editor.Next(); break;

			default:
				if (!char.IsControl(key.KeyChar))
					editor.Insert(key.KeyChar);

				break;
		}

		return ConsoleAction.None;
	}
}
