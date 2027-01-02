// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;

namespace Mosa.Tool.Lab;

// The full-screen client (implementation spec 15.5 and the
// interactive console spec). This is only the shell: terminal,
// keys, and redraws; the parts under Interactive\ decide.
internal static class InteractiveConsole
{
	private static readonly TimeSpan StartupWait = TimeSpan.FromSeconds(5);

	public static int Run(string[] args)
	{
		var host = "localhost";
		var port = 4100;

		for (var i = 0; i < args.Length; i++)
		{
			if (args[i] is "--host" or "-host" && i + 1 < args.Length)
			{
				host = args[++i];
			}
			else if (args[i] is "--port" or "-port" && i + 1 < args.Length
				&& int.TryParse(args[i + 1], CultureInfo.InvariantCulture, out var parsed) && parsed is > 0 and <= 65535)
			{
				port = parsed;
				i++;
			}
			else
			{
				Console.Error.WriteLine("Usage: Mosa.Tool.Lab -interactive [--host <host>] [--port <n>]");
				return 2;
			}
		}

		if (Console.IsInputRedirected || Console.IsOutputRedirected)
		{
			Console.Error.WriteLine("ERR -interactive needs a terminal.");
			return 2;
		}

		var model = new ConsoleModel(host, port, new CommandHistory(CommandHistory.DefaultPath));
		var keys = new KeyDispatcher(model);
		var updates = new ConcurrentQueue<Action>();

		using var session = new ConsoleSession(model, keys, updates.Enqueue);

		var elapsed = Stopwatch.StartNew();

		while (!session.TryConnect())
		{
			if (elapsed.Elapsed >= StartupWait)
			{
				Console.Error.WriteLine($"ERR no lab service answered at {host}:{port}.");
				return 1;
			}

			Thread.Sleep(200);
		}

		using var screen = new TerminalScreen();

		// The first frame precedes the first sync.
		model.Connected = true;
		session.Start();
		return Loop(model, keys, updates, session, screen);
	}

	private static int Loop(ConsoleModel model, KeyDispatcher keys, ConcurrentQueue<Action> updates, ConsoleSession session, TerminalScreen screen)
	{
		var size = (Width: 0, Height: 0);
		var clock = Stopwatch.StartNew();
		var second = -1L;
		string selected = null;

		while (true)
		{
			var dirty = false;

			// Bounded, so a serial flood cannot starve the keyboard.
			for (var i = 0; i < 1000 && updates.TryDequeue(out var update); i++)
			{
				update();
				dirty = true;
			}

			while (Console.KeyAvailable)
			{
				var action = keys.Dispatch(Console.ReadKey(true));
				dirty = true;

				switch (action.Kind)
				{
					case ConsoleActionKind.Quit:
						return 0;

					case ConsoleActionKind.Send:
						session.Send(action.Command, model.SelectedName);
						break;

					case ConsoleActionKind.Clone:
						session.Clone(action.Command);
						break;

					case ConsoleActionKind.Refresh:
						session.Refresh();
						break;
				}
			}

			var current = (Width: Console.WindowWidth, Height: Console.WindowHeight);

			if (current != size)
			{
				size = current;
				screen.Invalidate();
				dirty = true;
			}

			// Elapsed run times tick; this redraw asks the lab nothing.
			var now = (long)clock.Elapsed.TotalSeconds;

			if (now != second)
			{
				second = now;
				dirty = true;
			}

			if (dirty)
			{
				model.EnsureSelection();
				model.NoteChanges();

				if (model.SelectedName != selected)
				{
					selected = model.SelectedName;
					session.Select(selected);
				}

				screen.Draw(ScreenModel.Render(model, size.Width, size.Height));
			}

			Thread.Sleep(20);
		}
	}
}
