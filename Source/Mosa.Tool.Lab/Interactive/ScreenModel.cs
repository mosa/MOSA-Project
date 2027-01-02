// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;

namespace Mosa.Tool.Lab;

internal sealed record ScreenSpan(string Text, ScreenColor Color = ScreenColor.Default);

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

	private static readonly (char Key, string Action)[] DeviceKeys =
	{
		('o', "On"), ('f', "Off"), ('y', "Cycle"), ('c', "Clone"), ('w', "Wake"),
		('d', "Shutdown"), ('b', "Reboot"), ('x', "Reset"), ('r', "Run"), ('a', "Abort"), ('s', "Refresh"),
	};

	public static IReadOnlyList<ScreenLine> Render(ConsoleModel model, int width, int height)
	{
		width = Math.Max(width, 1);
		height = Math.Max(height, 1);

		// Fixed lines: header, devices header, serial header, command line, key strip.
		var flexible = Math.Max(height - 5, 0);
		var logLines = Math.Clamp(flexible - 3, 0, LogLines);
		var available = flexible - logLines;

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
		lines.Add(SerialHeader(model));
		lines.AddRange(RenderSerial(model, serialRows));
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

		var spans = new List<ScreenSpan>
		{
			new ScreenSpan($"{(device.Name == model.SelectedName ? "▸" : " ")} {device.Name.PadRight(nameWidth)}  "),
			new ScreenSpan(state.PadRight(8), state switch
			{
				"running" => ScreenColor.Green,
				"off" or "idle" => ScreenColor.Dim,
				"staged" => ScreenColor.Yellow,
				"failed" => ScreenColor.Red,
				_ => ScreenColor.Default,
			}),
		};

		var separator = " ";

		void Add(string text, ScreenColor color = ScreenColor.Default)
		{
			spans.Add(new ScreenSpan(separator));
			spans.Add(new ScreenSpan(text, color));
			separator = " · ";
		}

		if (device.ActiveRun != null)
		{
			Add($"run {device.ActiveRun}");
			Add(Elapsed(model.Clock() - device.RunStarted));
			Add(device.OwnRun ? "this" : "other", device.OwnRun ? ScreenColor.Default : ScreenColor.Magenta);
		}

		if (device.Image != null)
			Add($"image {device.Image}");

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

	private static string Elapsed(TimeSpan elapsed)
	{
		if (elapsed < TimeSpan.Zero)
			elapsed = TimeSpan.Zero;

		return elapsed.TotalHours >= 1
			? $"{(int)elapsed.TotalHours}:{elapsed.Minutes:D2}:{elapsed.Seconds:D2}"
			: $"{elapsed.Minutes}:{elapsed.Seconds:D2}";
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
				? new ScreenSpan("live", color)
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
			yield return first + i <= bottom ? ScreenLine.Of(serial[first + i]) : ScreenLine.Empty;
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

			yield return new ScreenLine(new[]
			{
				new ScreenSpan($"{entry.Time:HH:mm:ss} ", ScreenColor.Dim),
				new ScreenSpan(entry.Text, entry.Color),
			});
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

		if (model.Selected is { } selected)
		{
			var name = selected.Name;
			var highlighted = DeviceKeys
				.Select(deviceKey => (deviceKey.Key, Index: name.IndexOf(deviceKey.Key.ToString(), StringComparison.OrdinalIgnoreCase)))
				.Where(deviceKey => deviceKey.Index >= 0)
				.ToDictionary(deviceKey => deviceKey.Index, deviceKey => deviceKey.Key);
			var position = 0;

			foreach (var index in highlighted.Keys.OrderBy(index => index))
			{
				if (index > position)
					spans.Add(new ScreenSpan(name[position..index], ScreenColor.Dim));

				spans.Add(new ScreenSpan(name[index].ToString(), ScreenColor.Bright));
				position = index + 1;
			}

			if (position < name.Length)
				spans.Add(new ScreenSpan(name[position..], ScreenColor.Dim));

			foreach (var (key, action) in DeviceKeys.Where(deviceKey => name.IndexOf(deviceKey.Key.ToString(), StringComparison.OrdinalIgnoreCase) < 0))
			{
				spans.Add(new ScreenSpan(" ", ScreenColor.Dim));
				spans.Add(new ScreenSpan(key.ToString(), ScreenColor.Bright));
				spans.Add(new ScreenSpan($":{action}", ScreenColor.Dim));
			}

			spans.Add(new ScreenSpan("  ", ScreenColor.Dim));
		}

		spans.Add(new ScreenSpan("Q:quit  ?:help  /:command  Tab:pane", ScreenColor.Dim));
		return new ScreenLine(spans);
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
