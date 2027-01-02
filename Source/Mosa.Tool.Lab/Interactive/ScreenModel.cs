// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;

namespace Mosa.Tool.Lab;

internal sealed record ScreenSpan(string Text, ScreenColor Color = ScreenColor.Default, bool Bright = false);

internal sealed record ScreenLine(IReadOnlyList<ScreenSpan> Spans, bool Reverse = false, bool Bold = false)
{
	public static readonly ScreenLine Empty = new ScreenLine(Array.Empty<ScreenSpan>());

	public string Text => string.Concat(Spans.Select(span => span.Text));

	public static ScreenLine Of(string text, ScreenColor color = ScreenColor.Default)
		=> new ScreenLine(new[] { new ScreenSpan(text, color) });
}

// Lays the model out for a terminal of the given size: exactly
// `height` lines, none wider than `width`.
internal static class ScreenModel
{
	private const int LogLines = 3;

	private const int DeviceStateWidth = 8;
	private const int PowerDurationWidth = 5;

	private static readonly (char Key, string Action)[] DeviceKeys =
	{
		('o', "on"), ('f', "off"), ('y', "cycle"), ('c', "clone"), ('w', "wake"),
		('d', "shutdown"), ('b', "reboot"), ('x', "reset"), ('r', "run"), ('a', "abort"), ('s', "refresh"),
	};

	public static IReadOnlyList<ScreenLine> Render(ConsoleModel model, int width, int height)
	{
		width = Math.Max(width, 1);
		height = Math.Max(height, 1);

		// Fixed lines: header, devices header, serial header, command line, key strip.
		var flexible = Math.Max(height - 5, 0);
		var logLines = Math.Clamp(flexible - 3, 0, LogLines);
		var separators = height >= 7 ? 2 : 0;
		var available = Math.Max(flexible - logLines - separators, 0);

		var visible = model.Visible;
		var needed = visible.Count == 0 ? 1 : visible.Sum(EntryHeight);
		var share = Math.Max(available / 2, 2);
		var deviceRows = Math.Min(Math.Min(needed, share), Math.Max(available - 1, 0));
		var serialRows = available - deviceRows;

		var devices = RenderDevices(model, visible, deviceRows, out var above, out var below);
		var lines = new List<ScreenLine>(height)
		{
			Header(model),
			DevicesHeader(model, visible.Count, above, below),
		};

		lines.AddRange(devices);

		if (separators > 0)
			lines.Add(ScreenLine.Of(new string('=', width), ScreenColor.Green));

		lines.Add(SerialHeader(model));
		lines.AddRange(RenderSerial(model, serialRows));

		if (separators > 0)
			lines.Add(ScreenLine.Of(new string('=', width), ScreenColor.Green));

		lines.AddRange(RenderLog(model, logLines));
		lines.Add(CommandLine(model, width));
		lines.Add(KeyStrip(model));

		while (lines.Count > height)
			lines.RemoveAt(lines.Count - 1);

		return lines.Select(line => Fit(line, width)).ToList();
	}

	private static int EntryHeight(DeviceView device) => device.Activity == null ? 1 : 2;

	private static ScreenLine Header(ConsoleModel model) => new ScreenLine(new[]
	{
		new ScreenSpan($"MOSA Lab — {model.Host}:{model.Port} · instance {model.Instance} · "),
		model.Connected
			? new ScreenSpan("● connected", ScreenColor.Green)
			: new ScreenSpan("disconnected — retrying", ScreenColor.Yellow),
	}, Bold: true);

	private static ScreenLine DevicesHeader(ConsoleModel model, int admitted, int above, int below)
	{
		var total = model.Devices.Count;
		var count = model.Filter == DeviceFilter.All ? $"{total} registered" : $"{admitted} of {total}";
		var text = $"DEVICES — filter: {ConsoleModel.FilterName(model.Filter)} · {count}";

		if (above > 0)
			text += $" · {above} above";

		if (below > 0)
			text += $" · {below} below";

		return ScreenLine.Of(text, model.Focus == PaneFocus.Devices ? ScreenColor.Cyan : ScreenColor.Default);
	}

	private static List<ScreenLine> RenderDevices(ConsoleModel model, IReadOnlyList<DeviceView> visible, int rows, out int above, out int below)
	{
		var lines = new List<ScreenLine>(rows);
		above = 0;
		below = 0;

		if (visible.Count == 0)
		{
			if (rows > 0)
				lines.Add(ScreenLine.Of("  no devices", ScreenColor.Dim));

			return lines;
		}

		var selected = 0;

		for (var i = 0; i < visible.Count; i++)
		{
			if (visible[i].Name == model.SelectedName)
				selected = i;
		}

		// Keep the selection visible, and leave no gap at the end.
		var top = Math.Clamp(model.DeviceTop, 0, selected);

		while (top < selected && Height(top, selected) > rows)
			top++;

		while (top > 0 && Height(top - 1, visible.Count - 1) <= rows)
			top--;

		model.DeviceTop = top;

		var nameWidth = visible.Max(device => device.Name.Length);
		var shown = 0;

		for (var i = top; i < visible.Count && lines.Count < rows; i++)
		{
			var device = visible[i];
			var bold = device.Name == model.LastChanged;

			lines.Add(DeviceLine(model, device, nameWidth) with { Reverse = device.Name == model.SelectedName, Bold = bold });
			shown++;

			if (device.Activity != null && lines.Count < rows)
				lines.Add(ActivityLine(device));
		}

		above = top;
		below = visible.Count - top - shown;
		model.DevicePage = Math.Max(shown, 1);

		while (lines.Count < rows)
			lines.Add(ScreenLine.Empty);

		return lines;

		int Height(int first, int last)
		{
			var height = 0;

			for (var i = first; i <= last; i++)
				height += EntryHeight(visible[i]);

			return height;
		}
	}

	private static ScreenLine DeviceLine(ConsoleModel model, DeviceView device, int nameWidth)
	{
		var state = device.State;
		var powerColor = state is "starting" or "stopping" ? ScreenColor.Yellow : ScreenColor.Default;

		var spans = new List<ScreenSpan>
		{
			new ScreenSpan($"{(device.Name == model.SelectedName ? "▸" : " ")} {device.Name.PadRight(nameWidth)}  "),
			new ScreenSpan(state.PadRight(DeviceStateWidth), state switch
			{
				"running" => ScreenColor.Green,
				"off" or "idle" => ScreenColor.Dim,
				"starting" or "stopping" or "staged" => ScreenColor.Yellow,
				"failed" => ScreenColor.Red,
				_ => ScreenColor.Default,
			}),
		};

		var duration = device.PowerSince is { } since ? PowerDuration(model.Clock() - since) : "";
		spans.Add(new ScreenSpan(" "));
		spans.Add(new ScreenSpan(duration.PadRight(PowerDurationWidth), powerColor));
		var separator = " · ";

		void Add(string text, ScreenColor color = ScreenColor.Default)
		{
			spans.Add(new ScreenSpan(separator));
			spans.Add(new ScreenSpan(text, color));
			separator = " · ";
		}

		if (device.ActiveRun != null)
		{
			Add($"run {device.ActiveRun}");
			Add(device.OwnRun ? "this" : "other", device.OwnRun ? ScreenColor.Default : ScreenColor.Magenta);
		}

		if (device.Image != null)
		{
			spans.Add(new ScreenSpan(separator));
			spans.Add(new ScreenSpan(device.Image, ScreenColor.Cyan));
		}

		if (device.GdbPort != null)
			Add($"gdb :{device.GdbPort}");

		return new ScreenLine(spans);
	}

	private static ScreenLine ActivityLine(DeviceView device)
	{
		var color = device.Activity switch
		{
			"Testing" or "Building" => ScreenColor.Cyan,
			_ => ScreenColor.Yellow,
		};

		var spans = new List<ScreenSpan> { new ScreenSpan("    "), new ScreenSpan(device.Activity, color) };

		if (device.ActivityDescription != null)
			spans.Add(new ScreenSpan($" — {device.ActivityDescription}"));

		return new ScreenLine(spans);
	}

	private static string PowerDuration(TimeSpan elapsed)
	{
		if (elapsed < TimeSpan.Zero)
			elapsed = TimeSpan.Zero;

		if (elapsed.TotalDays >= 1)
			return $"{(int)elapsed.TotalDays}d {elapsed.Hours}h";

		if (elapsed.TotalHours >= 1)
			return $"{(int)elapsed.TotalHours}h {elapsed.Minutes}m";

		if (elapsed.TotalMinutes >= 1)
			return $"{(int)elapsed.TotalMinutes}m {elapsed.Seconds}s";

		return $"{(int)elapsed.TotalSeconds}s";
	}

	private static ScreenLine SerialHeader(ConsoleModel model)
	{
		var serial = model.Serial;
		var color = model.Focus == PaneFocus.Serial ? ScreenColor.Cyan : ScreenColor.Default;

		if (serial == null)
			return ScreenLine.Of("SERIAL", color);

		var device = model.Find(model.SelectedName);
		var run = device?.ActiveRun ?? serial.Run ?? device?.LastRun;
		var text = $"SERIAL — {model.SelectedName}{(run == null ? "" : $" · run {run}")} · ";

		return new ScreenLine(new[]
		{
			new ScreenSpan(text, color),
			serial.Following
				? new ScreenSpan("live", ScreenColor.Green, Bright: true)
				: new ScreenSpan($"scrolled up · {serial.NewLines} new line{(serial.NewLines == 1 ? "" : "s")}", ScreenColor.Yellow),
		});
	}

	private static IEnumerable<ScreenLine> RenderSerial(ConsoleModel model, int rows)
	{
		var serial = model.Serial;
		model.SerialPage = Math.Max(rows, 1);

		var bottom = serial?.Bottom ?? -1;
		var first = Math.Max(bottom - rows + 1, 0);

		for (var i = 0; i < rows; i++)
			yield return first + i <= bottom ? RenderSerialLine(serial[first + i]) : ScreenLine.Empty;
	}

	private static ScreenLine RenderSerialLine(string text)
	{
		if (!TryGetLevelMarker(text, out var markerLength, out var level))
			return ScreenLine.Of(text);

		var markerColor = level switch
		{
			'T' or 'D' => ScreenColor.Blue,
			'I' => ScreenColor.Green,
			'W' => ScreenColor.Yellow,
			'E' => ScreenColor.Red,
			_ => ScreenColor.Default,
		};
		var textColor = level switch
		{
			'T' => ScreenColor.Dim,
			'W' => ScreenColor.Yellow,
			'E' => ScreenColor.Red,
			_ => ScreenColor.Default,
		};

		return new ScreenLine(new[]
		{
			new ScreenSpan(text[..markerLength], markerColor),
			new ScreenSpan(text[markerLength..], textColor, Bright: level == 'I'),
		});
	}

	private static bool TryGetLevelMarker(string text, out int markerLength, out char level)
	{
		markerLength = 0;
		level = '\0';

		if (text.Length < 4 || text[0] != 'M')
			return false;

		var index = 1;

		while (index < text.Length && char.IsAsciiDigit(text[index]))
			index++;

		if (index == 1 || index + 1 >= text.Length || text[index] != ' ' || text[index + 1] is not ('T' or 'D' or 'I' or 'W' or 'E'))
			return false;

		level = text[index + 1];
		markerLength = index + 2;

		return markerLength == text.Length || text[markerLength] == ' ';
	}

	private static IEnumerable<ScreenLine> RenderLog(ConsoleModel model, int rows)
	{
		var first = model.Log.Count - rows;

		for (var i = first; i < first + rows; i++)
		{
			if (i < 0)
			{
				yield return ScreenLine.Empty;
				continue;
			}

			var entry = model.Log[i];
			var spans = new List<ScreenSpan> { new ScreenSpan($"{entry.Time:HH:mm:ss} ", ScreenColor.Dim) };

			if (entry.DeviceName != null && entry.Text.StartsWith(entry.DeviceName + ": ", StringComparison.Ordinal))
			{
				spans.Add(new ScreenSpan(entry.DeviceName, ScreenColor.Cyan));
				spans.Add(new ScreenSpan(entry.Text[(entry.DeviceName.Length)..], entry.Color));
			}
			else if (entry.DeviceName != null && entry.Text.IndexOf("device=" + entry.DeviceName, StringComparison.Ordinal) is var deviceIndex && deviceIndex >= 0)
			{
				var nameIndex = deviceIndex + "device=".Length;
				spans.Add(new ScreenSpan(entry.Text[..nameIndex], entry.Color));
				spans.Add(new ScreenSpan(entry.DeviceName, ScreenColor.Cyan));
				spans.Add(new ScreenSpan(entry.Text[(nameIndex + entry.DeviceName.Length)..], entry.Color));
			}
			else
				spans.Add(new ScreenSpan(entry.Text, entry.Color));

			yield return new ScreenLine(spans);
		}
	}

	private static ScreenLine CommandLine(ConsoleModel model, int width)
	{
		if (!model.Editor.IsOpen)
			return ScreenLine.Empty;

		// Scroll horizontally so the cursor, drawn as a bar, stays on screen.
		var text = "/" + model.Editor.Text.Insert(model.Editor.Cursor, "▏");
		var start = Math.Max(model.Editor.Cursor + 3 - width, 0);

		return ScreenLine.Of(text[start..]);
	}

	private static ScreenLine KeyStrip(ConsoleModel model)
	{
		if (model.Editor.IsOpen)
			return ScreenLine.Of("Enter send · Esc close · ↑↓ history · ←→ Home End edit", ScreenColor.Dim);

		var spans = new List<ScreenSpan>();
		var selected = model.Selected;

		if (selected != null)
		{
			spans.Add(new ScreenSpan(selected.Name, ScreenColor.Cyan));

			foreach (var (key, action) in DeviceKeys)
			{
				var index = action.IndexOf(key.ToString(), StringComparison.OrdinalIgnoreCase);

				if (index >= 0)
					AddWord(action, index);
				else
					AddKeyAction(key, action);
			}
		}

		AddWord("quit", 0);
		AddFixedKeyAction("?", "Help");
		AddFixedKeyAction("/", "Command");
		AddFixedKeyAction("Tab", "Pane");
		return new ScreenLine(spans);

		void AddWord(string word, int brightIndex)
		{
			AddSeparator();

			for (var index = 0; index < word.Length; index++)
				spans.Add(new ScreenSpan(word[index].ToString(), ScreenColor.Dim, index == brightIndex));
		}

		void AddKeyAction(char key, string action)
		{
			AddSeparator();
			spans.Add(new ScreenSpan(key.ToString(), ScreenColor.Yellow, Bright: true));
			spans.Add(new ScreenSpan(":" + char.ToUpperInvariant(action[0]) + action[1..], ScreenColor.Dim));
		}

		void AddFixedKeyAction(string key, string action)
		{
			AddSeparator();
			spans.Add(new ScreenSpan(key + ":" + action, ScreenColor.Dim));
		}

		void AddSeparator()
		{
			if (spans.Count > 0)
				spans.Add(new ScreenSpan(" ", ScreenColor.Dim));
		}
	}

	// Strips control characters and cuts the line to the width.
	private static ScreenLine Fit(ScreenLine line, int width)
	{
		var spans = new List<ScreenSpan>();
		var used = 0;

		foreach (var span in line.Spans)
		{
			if (used == width)
				break;

			var builder = new StringBuilder();

			foreach (var c in span.Text)
			{
				if (used == width)
					break;

				builder.Append(char.IsControl(c) ? ' ' : c);
				used++;
			}

			spans.Add(span with { Text = builder.ToString() });
		}

		// The selection highlight spans the whole line.
		if (line.Reverse && used < width)
			spans.Add(new ScreenSpan(new string(' ', width - used)));

		return line with { Spans = spans };
	}
}
