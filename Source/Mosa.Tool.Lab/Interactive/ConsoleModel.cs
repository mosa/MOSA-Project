// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Globalization;
using Mosa.Utility.Lab;

namespace Mosa.Tool.Lab;

internal enum DeviceFilter
{ All, Running, Leased, Free, AbsentDisabled }

internal enum PaneFocus
{ Devices, Serial }

internal enum ScreenColor
{ Default, Green, Dim, Yellow, Cyan, Blue, Magenta, Red }

internal sealed record LogEntry(DateTimeOffset Time, string Text, ScreenColor Color, string DeviceName = null);

// A run whose record must be read, because no event carries what is needed.
// Ending: the run is finishing, so its verdict is what is wanted.
internal sealed record RunQuery(string Device, string Run, bool Ending);

internal sealed class DeviceView
{
	public string Name { get; init; }

	public string Mac { get; set; }

	public string Kind { get; set; }

	// The lab's own state word.
	public string ServiceState { get; set; } = "free";

	public string Image { get; set; }

	public int? GdbPort { get; set; }

	public string Activity { get; set; }

	public string ActivityDescription { get; set; }

	public string ActiveRun { get; set; }

	public DateTimeOffset RunStarted { get; set; }

	public bool OwnRun { get; set; }

	public string LastRun { get; set; }

	public string LastResult { get; set; }

	public bool? Powered { get; set; }

	public string PowerStage { get; set; } = "off";

	public DateTimeOffset? PowerSince { get; set; }

	// The state as of the last change check.
	public string ShownState { get; set; }

	public string State
	{
		get
		{
			if (PowerStage is "starting" or "stopping")
				return PowerStage;

			if (ServiceState is "disabled" or "absent" or "staged" or "off" or "idle")
				return ServiceState;

			if (ActiveRun != null || ServiceState == "running" || (Kind == "virtual-qemu" && Powered == true))
				return "running";

			if (LastResult != null && LastResult != "PASS")
				return "failed";

			return Powered == false ? "off" : "idle";
		}
	}
}

// Everything on the screen. Owned by one thread; no terminal and no socket.
internal sealed class ConsoleModel
{
	private const int LogCapacity = 500;

	private readonly Dictionary<string, Scrollback> scrollbacks = new Dictionary<string, Scrollback>(StringComparer.Ordinal);
	private readonly HashSet<string> ownRuns = new HashSet<string>(StringComparer.Ordinal);

	public ConsoleModel(string host, int port, CommandHistory history = null)
	{
		Host = host;
		Port = port;
		Editor = new CommandEditor(history ?? new CommandHistory());
	}

	public string Host { get; }

	public int Port { get; }

	public string Instance { get; set; } = "?";

	public bool Connected { get; set; }

	public List<DeviceView> Devices { get; } = new List<DeviceView>();

	public DeviceFilter Filter { get; private set; }

	public PaneFocus Focus { get; set; }

	// The selected device; kept while a filter admits nothing, so the serial pane stays on it.
	public string SelectedName { get; private set; }

	public string LastChanged { get; private set; }

	public List<LogEntry> Log { get; } = new List<LogEntry>();

	public CommandEditor Editor { get; }

	// View metrics the renderer sets for paging.
	public int DeviceTop { get; set; }

	public int DevicePage { get; set; } = 1;

	public int SerialPage { get; set; } = 1;

	public Func<DateTimeOffset> Clock { get; set; } = () => DateTimeOffset.Now;

	public IReadOnlyList<DeviceView> Visible => Devices.Where(device => Admits(Filter, device)).ToList();

	public DeviceView Selected => Visible.FirstOrDefault(device => device.Name == SelectedName);

	public Scrollback Serial => SelectedName == null ? null : ScrollbackFor(SelectedName);

	public DeviceView Find(string name)
		=> Devices.FirstOrDefault(device => device.Name == name)
			?? Devices.FirstOrDefault(device => string.Equals(device.Mac, name, StringComparison.OrdinalIgnoreCase));

	public void DropScrollback(string device) => scrollbacks.Remove(device);

	public Scrollback ScrollbackFor(string device)
	{
		if (!scrollbacks.TryGetValue(device, out var scrollback))
			scrollbacks[device] = scrollback = new Scrollback();

		return scrollback;
	}

	private static bool Admits(DeviceFilter filter, DeviceView device) => filter switch
	{
		DeviceFilter.Running => device.State == "running",
		DeviceFilter.Leased => device.ServiceState == "leased",
		DeviceFilter.Free => device.ServiceState == "free",
		DeviceFilter.AbsentDisabled => device.ServiceState is "absent" or "disabled",
		_ => true,
	};

	public static string FilterName(DeviceFilter filter)
		=> filter == DeviceFilter.AbsentDisabled ? "absent+disabled" : filter.ToString().ToLowerInvariant();

	public void CycleFilter(int direction)
	{
		var count = Enum.GetValues<DeviceFilter>().Length;
		Filter = (DeviceFilter)(((int)Filter + direction + count) % count);
		DeviceTop = 0;
		EnsureSelection();
	}

	public void EnsureSelection()
	{
		var visible = Visible;

		if (visible.Count != 0 && visible.All(device => device.Name != SelectedName))
			Select(visible[0].Name);
	}

	public void MoveSelection(int delta)
	{
		var visible = Visible;

		if (visible.Count == 0)
			return;

		var index = 0;

		for (var i = 0; i < visible.Count; i++)
		{
			if (visible[i].Name == SelectedName)
				index = i;
		}

		Select(visible[(int)Math.Clamp((long)index + delta, 0, visible.Count - 1)].Name);
	}

	public void Select(string name)
	{
		if (name == SelectedName)
			return;

		SelectedName = name;
		ScrollbackFor(name).Resume();
	}

	// Marks the most recently changed device, for the bold cue.
	public void NoteChanges()
	{
		foreach (var device in Devices)
		{
			var state = device.State;

			if (device.ShownState != null && device.ShownState != state)
				LastChanged = device.Name;

			device.ShownState = state;
		}
	}

	public void AddLog(string text, ScreenColor color = ScreenColor.Default, string deviceName = null)
	{
		Log.Add(new LogEntry(Clock(), text, color, deviceName));

		if (Log.Count > LogCapacity)
			Log.RemoveAt(0);
	}

	// A reconnect is a new session: what the old one learned about
	// runs, ownership, and activity is void. The operator's view
	// (selection, filter, scrollback, history, log) stays.
	public void ResetForNewSession()
	{
		ownRuns.Clear();
		LastChanged = null;

		foreach (var device in Devices)
		{
			device.Activity = null;
			device.ActivityDescription = null;
			device.ActiveRun = null;
			device.OwnRun = false;
			device.LastRun = null;
			device.LastResult = null;
			device.Powered = null;
			device.PowerStage = "off";
			device.PowerSince = null;
			device.GdbPort = null;
			device.ShownState = null;
		}
	}

	public void MarkOwnRun(string name, string run)
	{
		ownRuns.Add(run);

		if (Find(name) is { } device && device.ActiveRun == run)
			device.OwnRun = true;
	}

	internal static Dictionary<string, string> PairsOf(string line)
	{
		var pairs = new Dictionary<string, string>(StringComparer.Ordinal);

		try
		{
			Channel.ParsePairs(Channel.Split(line), 0, pairs, new List<string>());
		}
		catch (LabException)
		{
			pairs.Clear();
		}

		return pairs;
	}

	private static IEnumerable<Dictionary<string, string>> Rows(IEnumerable<string> lines)
		=> lines.Where(line => line.StartsWith("# ", StringComparison.Ordinal)).Select(line => PairsOf(line[2..]));

	private void ApplyPowerState(DeviceView device, string stage, string timestamp)
	{
		if (stage is not ("off" or "starting" or "on" or "stopping"))
			return;

		device.PowerStage = stage;
		device.Powered = stage != "off";

		if (stage == "off")
		{
			device.PowerSince = null;
			return;
		}

		if (timestamp != null && DateTimeOffset.TryParse(timestamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var since))
			device.PowerSince = since;
		else if (stage == "starting" && device.PowerSince == null)
			device.PowerSince = Clock();
	}

	// `list devices`: the registered devices, in registration order.
	public void ApplyDeviceList(IEnumerable<string> lines)
	{
		var devices = new List<DeviceView>();

		foreach (var row in Rows(lines))
		{
			if (!row.TryGetValue("device", out var name))
				continue;

			var device = Devices.FirstOrDefault(known => known.Name == name) ?? new DeviceView { Name = name };
			device.Mac = row.GetValueOrDefault("mac");
			device.Kind = row.GetValueOrDefault("kind");
			device.Image = row.GetValueOrDefault("image") is { } image && image != "none" ? image : null;

			if (row.TryGetValue("power-stage", out var stage))
				ApplyPowerState(device, stage, row.GetValueOrDefault("power-since"));
			else
			{
				var wasPowered = device.PowerStage != "off" || device.PowerSince.HasValue;
				device.PowerStage = "off";
				device.PowerSince = null;

				if (wasPowered)
					device.Powered = false;
			}

			SetServiceState(device, row.GetValueOrDefault("state"));
			SetActivityWord(device, row.GetValueOrDefault("activity"));
			devices.Add(device);
		}

		Devices.Clear();
		Devices.AddRange(devices);
	}

	public void ApplyStatus(IEnumerable<string> lines)
	{
		foreach (var row in Rows(lines))
		{
			if (!row.TryGetValue("device", out var name) || Find(name) is not { } device)
				continue;

			if (row.TryGetValue("state", out var state))
			{
				SetServiceState(device, state);
				device.Activity = row.GetValueOrDefault("activity");
				device.ActivityDescription = row.GetValueOrDefault("activity-description");
			}

			if (row.TryGetValue("power", out var power))
				ApplyPowerState(device, power, row.GetValueOrDefault("power-since"));

			if (row.TryGetValue("run", out var run))
			{
				StartRun(device, run, row.GetValueOrDefault("started"));

				if (row.TryGetValue("owner", out var owner))
					device.OwnRun = owner == "this";
			}
		}
	}

	public void ApplyPowerStatus(string name, IEnumerable<string> lines)
	{
		if (Find(name) is not { } device)
			return;

		foreach (var row in Rows(lines))
		{
			if (row.TryGetValue("power", out var power))
				ApplyPowerState(device, power, row.GetValueOrDefault("power-since"));
		}
	}

	// `list runs`: each device's newest run gives its verdict, or the active run's start.
	public void ApplyRuns(IEnumerable<string> lines)
	{
		var newest = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

		foreach (var row in Rows(lines))
		{
			if (!row.TryGetValue("device", out var name) || !row.TryGetValue("run", out var run))
				continue;

			if (!newest.TryGetValue(name, out var best) || RunNumber(run) > RunNumber(best["run"]))
				newest[name] = row;
		}

		foreach (var (name, row) in newest)
		{
			if (Find(name) is not { } device)
				continue;

			var result = row.GetValueOrDefault("result");

			if (result == "RUNNING" || row.GetValueOrDefault("state") == "active")
			{
				// A record left RUNNING by a dead lab is not a run.
				if (device.ServiceState == "running")
					StartRun(device, row["run"], row.GetValueOrDefault("started"));
			}
			else if (result != null)
			{
				device.LastRun = row["run"];
				device.LastResult = result;
			}
		}
	}

	public void ApplyShow(string name, IEnumerable<string> lines)
	{
		if (Find(name) is not { } device)
			return;

		string activity = null;
		string description = null;

		foreach (var line in lines)
		{
			if (!line.StartsWith("# ", StringComparison.Ordinal))
				continue;

			var row = PairsOf(line[2..]);

			activity = row.GetValueOrDefault("activity") ?? activity;
			description = row.GetValueOrDefault("activity-description") ?? description;

			if (row.TryGetValue("image", out var image))
				device.Image = image;

			if (row.TryGetValue("power-stage", out var stage))
				ApplyPowerState(device, stage, row.GetValueOrDefault("power-since"));

			if (row.TryGetValue("gdb", out var gdb) && int.TryParse(gdb[(gdb.LastIndexOf(':') + 1)..], out var port))
				device.GdbPort = port;
		}

		device.Activity = activity;
		device.ActivityDescription = description;
	}

	// `show run` for a finished run.
	public void ApplyRunRecord(string name, string run, IEnumerable<string> lines)
	{
		var record = new Dictionary<string, string>(StringComparer.Ordinal);

		foreach (var line in lines)
		{
			if (line.StartsWith("# ", StringComparison.Ordinal) && line.IndexOf('=') is var split && split > 2)
				record[line[2..split]] = line[(split + 1)..];
		}

		if (Find(name) is not { } device)
			return;

		if (!record.TryGetValue("result", out var result))
		{
			if (device.ActiveRun == run)
				StartRun(device, run, record.GetValueOrDefault("started"));

			return;
		}

		if (device.LastRun == run && device.LastResult == result && device.ActiveRun != run)
			return;

		FinishRun(device, run, result);
		AddLog($"{name}: run {run} finished: {result}", result == "PASS" ? ScreenColor.Green : ScreenColor.Red, name);
	}

	// A line that arrived on its own: a feedback event or a run
	// verdict. Returns a run to look up, when one is needed.
	public RunQuery ApplyLine(string line)
	{
		var isEvent = line.StartsWith("* ", StringComparison.Ordinal);
		var pairs = PairsOf(isEvent ? line[2..] : line);
		var name = pairs.GetValueOrDefault("device");
		var run = pairs.GetValueOrDefault("run");
		var device = name == null ? null : Find(name);
		var text = isEvent ? line[2..] : line;

		if (name != null && text.StartsWith($"device={name} ", StringComparison.Ordinal))
			text = $"{name}: {text[(name.Length + 8)..]}";

		AddLog(text, ColorOf(line, pairs, isEvent), name);

		if (!isEvent)
		{
			if (run == null)
				return null;

			if (pairs.TryGetValue("result", out var result))
			{
				// Verdicts go only to the run's owner.
				ownRuns.Add(run);

				if (device != null)
					FinishRun(device, run, result);
			}
			else if (line.EndsWith(" started", StringComparison.Ordinal))
			{
				MarkOwnRun(name, run);
			}

			return null;
		}

		if (device == null)
			return null;

		if (pairs.TryGetValue("activity", out var cleared) && cleared == "cleared")
		{
			device.Activity = null;
			device.ActivityDescription = null;
		}
		else if (IsActivitySet(line, pairs))
		{
			device.Activity = pairs["status"];
			device.ActivityDescription = pairs.GetValueOrDefault("description");
		}
		else if (pairs.TryGetValue("power", out var power))
		{
			ApplyPowerState(device, power, pairs.GetValueOrDefault("power-since"));
		}
		else if (device.Kind == "virtual-qemu" && line.Contains(" child-exited ", StringComparison.Ordinal))
		{
			device.Powered = false;
			device.PowerStage = "off";
			device.PowerSince = null;
		}
		else if (pairs.TryGetValue("lease", out var lease))
		{
			if (lease == "granted" && device.ServiceState == "free")
				device.ServiceState = "leased";
		}
		else if (line.Contains($" absent reason=", StringComparison.Ordinal))
		{
			device.ServiceState = "absent";
		}

		if (run == null || run == device.LastRun)
			return null;

		var ending = pairs.GetValueOrDefault("stage") == "validating" || line.Contains(" child-exited ", StringComparison.Ordinal);
		var unknown = device.ActiveRun != run;

		if (pairs.ContainsKey("stage") || unknown)
			StartRun(device, run, null);

		// Others' verdicts are not sent, and a run met midway has no start time yet.
		return (ending && !device.OwnRun) || unknown ? new RunQuery(device.Name, run, ending) : null;
	}

	private static bool IsActivitySet(string line, Dictionary<string, string> pairs)
		=> pairs.ContainsKey("status") && line.Contains(" activity status=", StringComparison.Ordinal);

	private static ScreenColor ColorOf(string line, Dictionary<string, string> pairs, bool isEvent)
	{
		if (line.StartsWith("ERR", StringComparison.Ordinal)
			|| (isEvent && (line.Contains(" child-exited ", StringComparison.Ordinal) || line.Contains(" check-failed ", StringComparison.Ordinal))))
			return ScreenColor.Red;

		if ((line == "OK" || line.StartsWith("OK ", StringComparison.Ordinal)) || pairs.GetValueOrDefault("result") == "PASS")
			return ScreenColor.Green;

		return isEvent && (IsActivitySet(line, pairs) || pairs.GetValueOrDefault("activity") == "cleared")
			? ScreenColor.Magenta
			: ScreenColor.Default;
	}

	private static long RunNumber(string run) => long.TryParse(run, out var number) ? number : 0;

	private static void SetServiceState(DeviceView device, string state)
	{
		if (state == null)
			return;

		device.ServiceState = state;

		if (state != "running")
		{
			device.ActiveRun = null;
			device.OwnRun = false;
		}
	}

	private static void SetActivityWord(DeviceView device, string word)
	{
		if (device.Activity == word)
			return;

		device.Activity = word;
		device.ActivityDescription = null;
	}

	private void StartRun(DeviceView device, string run, string started)
	{
		if (device.ActiveRun != run)
		{
			device.ActiveRun = run;
			device.RunStarted = Clock();
			device.OwnRun = ownRuns.Contains(run);
			device.LastResult = null;
		}

		device.ServiceState = "running";

		if (DateTimeOffset.TryParse(started, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time))
			device.RunStarted = time;
	}

	private static void FinishRun(DeviceView device, string run, string result)
	{
		if (device.ActiveRun == run)
		{
			device.ActiveRun = null;
			device.OwnRun = false;

			if (device.ServiceState == "running")
				device.ServiceState = "free";
		}

		device.LastRun = run;
		device.LastResult = result;
	}
}
