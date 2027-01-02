// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

public sealed record DeviceInfo(string Name, string Mac, string Kind, string State, string Image, string Run);

public sealed record RunRecord(string Device, string Run, string Result, string Started);

public sealed record RunResult(string Result, string Stage, string Detail, double DurationSeconds, long SerialBytes);

// A run in flight, returned by Run(). Its verdict arrives
// asynchronously and completes Completion; its serial arrives
// through SerialReceived as raw bytes, flushed per chunk as the
// guest emits them - never held for a block boundary or the end
// of the run. (The Unit Test Engine's live-streaming requirement,
// spec 22: reading serial.log afterwards is the fallback, not
// the integration.)
public sealed class RunHandle
{
	private readonly TaskCompletionSource<RunResult> completion = new TaskCompletionSource<RunResult>(TaskCreationOptions.RunContinuationsAsynchronously);

	internal RunHandle(string device, string id)
	{
		Device = device;
		Id = id;
	}

	public string Device { get; }

	// The run's id, bound when the lab's started line (or the
	// run's first serial block or verdict, whichever the pump
	// sees first) names it. Null only in the instant between
	// Run() being called and the lab answering.
	public string Id { get; private set; }

	internal void Bind(string id) => Id ??= id;

	public event Action<byte[]> SerialReceived;

	public Task<RunResult> Completion => completion.Task;

	internal void OnSerial(byte[] raw) => SerialReceived?.Invoke(raw);

	internal void Complete(RunResult result) => completion.TrySetResult(result);
}

// The client surface, shared by Lab (in-process) and LabClient
// (over TCP): one method surface, one error vocabulary - a wire
// ERR is a LabException with the protocol's code, whichever side
// of the socket the caller sits on. Underneath, the transport
// multiplexes the single connection into the logical channels
// these methods imply (spec 11.5): commands, per-device serial,
// per-device QMP. GDB is the one channel not carried here - the
// lab publishes its endpoint (Show reports it) and the debugger
// connects directly.
public abstract class LabClientBase : IDisposable
{
	private readonly LabTransport transport;

	// The transport stays internal; subclasses that speak
	// the wire directly (LabClient's upload) go through here.
	protected List<string> UploadViaTransport(string command, IReadOnlyList<UploadBlock> blocks)
		=> transport.Upload(command, blocks);

	private readonly Dictionary<string, RunHandle> activeRuns = new Dictionary<string, RunHandle>(StringComparer.Ordinal);
	private readonly Dictionary<string, RunHandle> pendingRuns = new Dictionary<string, RunHandle>(StringComparer.Ordinal);
	private readonly object runsLock = new object();

	protected LabClientBase(Stream stream)
	{
		transport = new LabTransport(stream);
		transport.LineReceived += OnLine;
		transport.BlockReceived += OnBlock;
	}

	public string Greeting => transport.Greeting;

	// --- streams --------------------------------------------------

	// For clients that present the whole connection rather than
	// call single operations. Both events are raised on the
	// transport's pump thread: handlers must only hand off, never
	// issue a command.
	public event Action<string> LineReceived
	{
		add => transport.LineReceived += value;
		remove => transport.LineReceived -= value;
	}

	public event Action<DataBlock> BlockReceived
	{
		add => transport.BlockReceived += value;
		remove => transport.BlockReceived -= value;
	}

	// Completes when the connection to the lab has closed.
	public Task Closed => transport.Closed;

	// Sends one command line as written and returns its whole
	// reply; an ERR is returned, not thrown.
	// completed, when given, runs on the pump thread ahead of any
	// line that follows the reply; like the events, it may only hand off.
	public IReadOnlyList<string> Execute(string line, Action<IReadOnlyList<string>> completed = null)
	{
		ArgumentNullException.ThrowIfNull(line);

		if (line.AsSpan().IndexOfAny('\r', '\n') >= 0)
			throw new LabException("bad-command", "A command is a single line.");

		return transport.Transact(line, completed);
	}

	// --- plumbing -------------------------------------------------

	protected List<string> Command(string line)
	{
		var lines = transport.Transact(line);
		EnsureOk(lines);
		return lines;
	}

	protected static void EnsureOk(List<string> lines)
	{
		var final = lines[^1];

		if (final.StartsWith("ERR"))
			throw ParseError(final);
	}

	private static LabException ParseError(string line)
	{
		var parts = line.Split(' ', 3);
		var code = parts.Length > 1 && !parts[1].Contains('=') ? parts[1] : "internal";
		var message = parts.Length > 2 ? parts[2] : line;

		return new LabException(code, message);
	}

	private static Dictionary<string, string> PairsOf(string line)
	{
		var pairs = new Dictionary<string, string>(StringComparer.Ordinal);
		var bare = new List<string>();
		Channel.ParsePairs(Channel.Split(line), 0, pairs, bare);
		return pairs;
	}

	private static List<Dictionary<string, string>> ReplyData(List<string> lines)
	{
		var rows = new List<Dictionary<string, string>>();

		foreach (var line in lines)
		{
			if (line.StartsWith("# "))
				rows.Add(PairsOf(line[2..]));
		}

		return rows;
	}

	private static string PairArgument(string key, string value) => $"{key}={Channel.Quote(value)}";

	private static string BuildArguments(IDictionary<string, string> pairs)
	{
		var parts = new List<string>();

		if (pairs != null)
		{
			foreach (var pair in pairs)
				parts.Add(PairArgument(pair.Key, pair.Value));
		}

		return parts.Count == 0 ? "" : " " + string.Join(" ", parts);
	}

	private void OnLine(string line)
	{
		if (!line.Contains(" result="))
			return;

		var pairs = PairsOf(line);

		if (!pairs.TryGetValue("run", out var runId))
			return;

		RunHandle handle;

		lock (runsLock)
		{
			if (!activeRuns.Remove(runId, out handle))
			{
				// The verdict can beat the started response back
				// to the pump: adopt the pending handle for the
				// line's device instead of dropping the verdict.
				if (!pairs.TryGetValue("device", out var deviceName) || !pendingRuns.TryGetValue(deviceName, out handle))
					return;

				handle.Bind(runId);
			}
		}

		handle.Complete(new RunResult(
			pairs.TryGetValue("result", out var result) ? result : "ERROR",
			pairs.TryGetValue("stage", out var stage) ? stage : null,
			pairs.TryGetValue("detail", out var detail) ? detail : null,
			pairs.TryGetValue("duration", out var duration) && double.TryParse(duration, System.Globalization.CultureInfo.InvariantCulture, out var seconds) ? seconds : 0,
			pairs.TryGetValue("serial-bytes", out var serial) && long.TryParse(serial, out var bytes) ? bytes : 0));
	}

	private void OnBlock(DataBlock block)
	{
		if (block.Kind != "serial" || block.Run == null)
			return;

		RunHandle handle;

		lock (runsLock)
		{
			if (!activeRuns.TryGetValue(block.Run, out handle))
			{
				if (block.Device == null || !pendingRuns.TryGetValue(block.Device, out handle))
					return;

				handle.Bind(block.Run);
			}
		}

		// hex is the lossless streaming format: the payload is
		// hex text, the event carries the raw bytes. text blocks
		// carry the lab's escaped text as-is.
		handle.OnSerial(block.Format == "hex"
			? Convert.FromHexString(System.Text.Encoding.ASCII.GetString(block.Payload))
			: block.Payload);
	}

	// --- lab and devices -------------------------------------------

	public string Version() => Command("version")[^1]["OK ".Length..];

	public IReadOnlyList<DeviceInfo> ListDevices(string state = null)
	{
		var lines = Command("list devices" + (state == null ? "" : $" state={state}"));
		var devices = new List<DeviceInfo>();

		foreach (var row in ReplyData(lines))
		{
			devices.Add(new DeviceInfo(
				row.TryGetValue("device", out var name) ? name : "",
				row.TryGetValue("mac", out var mac) ? mac : "",
				row.TryGetValue("kind", out var kind) ? kind : "",
				row.TryGetValue("state", out var deviceState) ? deviceState : "",
				row.TryGetValue("image", out var image) ? image : null,
				row.TryGetValue("run", out var run) ? run : null));
		}

		return devices;
	}

	public DeviceInfo Register(string name, IDictionary<string, string> config = null, bool overrideExisting = false)
	{
		var pairs = new Dictionary<string, string>(StringComparer.Ordinal);

		if (config != null)
		{
			foreach (var pair in config)
				pairs[pair.Key] = pair.Value;
		}

		pairs["name"] = name;
		var final = Command("register device" + BuildArguments(pairs) + (overrideExisting ? " -override" : ""))[^1];
		var registered = PairsOf(final);
		var mac = registered.TryGetValue("mac", out var address) ? address : "";
		var kind = pairs.TryGetValue("kind", out var explicitKind) ? explicitKind : "physical";

		if (!pairs.ContainsKey("kind") && pairs.ContainsKey("template"))
		{
			var actual = Show(mac);

			if (actual.TryGetValue("kind", out var templateKind))
				kind = templateKind;
		}

		return new DeviceInfo(name, mac, kind, "free", null, null);
	}

	public DeviceInfo Clone(string device, string name, string mac = null)
	{
		var command = $"clone device={Channel.Quote(device)} name={Channel.Quote(name)}"
			+ (mac == null ? "" : $" mac={Channel.Quote(mac)}");

		var cloned = PairsOf(Command(command)[^1]);
		var address = cloned.TryGetValue("mac", out var assigned) ? assigned : "";
		var kind = Show(name).TryGetValue("kind", out var actual) ? actual : "physical";

		return new DeviceInfo(name, address, kind, "free", null, null);
	}

	public void Unregister(string device) => Command($"unregister device={Channel.Quote(device)}");

	public void Enable(string device) => Command($"enable device={Channel.Quote(device)}");

	public void Disable(string device) => Command($"disable device={Channel.Quote(device)}");

	public void Select(string device) => Command(device == null ? "select none" : $"select {Channel.Quote(device)}");

	public string Selected()
	{
		foreach (var row in ReplyData(Command("select")))
		{
			if (row.TryGetValue("selected", out var selected))
				return selected == "none" ? null : selected;
		}

		return null;
	}

	public IReadOnlyDictionary<string, string> Show(string device)
	{
		var merged = new Dictionary<string, string>(StringComparer.Ordinal);

		foreach (var row in ReplyData(Command($"show device={Channel.Quote(device)}")))
		{
			foreach (var pair in row)
				merged[pair.Key] = pair.Value;
		}

		return merged;
	}

	public void Config(string device, IDictionary<string, string> pairs)
		=> Command($"config device={Channel.Quote(device)}" + BuildArguments(pairs));

	public void Template(string device, string templates)
		=> Command("template" + (device == null ? "" : $" device={Channel.Quote(device)}") + " " + Channel.Quote(templates));

	public IReadOnlyDictionary<string, string> ShowLab()
	{
		var merged = new Dictionary<string, string>(StringComparer.Ordinal);

		foreach (var row in ReplyData(Command("show lab")))
		{
			foreach (var pair in row)
				merged[pair.Key] = pair.Value;
		}

		return merged;
	}

	public void ConfigLab(IDictionary<string, string> pairs)
		=> Command("config lab" + BuildArguments(pairs));

	// --- images and runs -------------------------------------------

	public void FileImage(string device, string imagePath, string manifestPath = null, string platform = null)
		=> Command($"file device={Channel.Quote(device)} image={Channel.Quote(imagePath)}" + (manifestPath == null ? "" : $" manifest={Channel.Quote(manifestPath)}") + (platform == null ? "" : $" platform={Channel.Quote(platform)}"));

	public void FileKernel(string device, string kernelPath, string platform = null)
		=> Command($"file device={Channel.Quote(device)} kernel={Channel.Quote(kernelPath)}" + (platform == null ? "" : $" platform={Channel.Quote(platform)}"));

	public string PackageImage(string device)
	{
		var line = Command($"package device={Channel.Quote(device)}")[^1];
		return PairsOf(line).TryGetValue("package", out var package) ? package : null;
	}

	// Filing by upload (protocol 4.1, v2): the bytes travel
	// over the connection instead of naming a path on the
	// lab's filesystem. The base implementation is the path
	// form - correct in-process and wherever the client
	// shares the lab's filesystem; LabClient overrides it
	// with the wire upload.
	public virtual void UploadImage(string device, string imagePath, string manifestPath = null, bool gzip = false)
		=> FileImage(device, imagePath, manifestPath);

	// Image retrieval (protocol 4.2, v2): the device's filed
	// image arrives as data blocks and is laid out in the
	// folder in filing shape (manifest.txt, the artifact,
	// files/ for a loose set). Returns the image identity.
	public string DownloadImage(string device, string folder)
	{
		var blocks = new List<DataBlock>();
		void Collect(DataBlock block)
		{
			if (block.Device == device)
				blocks.Add(block);
		}

		transport.BlockReceived += Collect;

		List<string> lines;

		try
		{
			lines = Command($"get image device={Channel.Quote(device)}");
		}
		finally
		{
			transport.BlockReceived -= Collect;
		}

		Directory.CreateDirectory(folder);

		foreach (var block in blocks)
		{
			var target = block.Kind == "manifest"
				? Path.Combine(folder, ImageManifest.FileName)
				: SafeJoin(folder, block.Name ?? throw new LabException("internal", "A retrieved block arrived without a name."));
			Directory.CreateDirectory(Path.GetDirectoryName(target));
			File.WriteAllBytes(target, block.Payload);
		}

		return PairsOf(lines[^1]).TryGetValue("image", out var identity) ? identity : null;
	}

	private static string SafeJoin(string root, string name)
	{
		if (string.IsNullOrEmpty(name) || Path.IsPathRooted(name))
			throw new LabException("internal", $"A retrieved block name must be a relative path, got \"{name}\".");

		var full = Path.GetFullPath(Path.Combine(root, name));

		if (!full.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar))
			throw new LabException("internal", $"A retrieved block name escapes its folder: \"{name}\".");

		return full;
	}

	public void Stage(string device, string imagePath = null, string checksPath = null, string platform = null)
		=> Command($"stage device={Channel.Quote(device)}"
			+ (imagePath == null ? "" : $" image={Channel.Quote(imagePath)}")
			+ (checksPath == null ? "" : $" checks={Channel.Quote(checksPath)}")
			+ (platform == null ? "" : $" platform={Channel.Quote(platform)}"));

	// Starts a run and returns its handle. serialMode defaults
	// to hex because that is the lossless stream: SerialReceived
	// delivers the guest's raw bytes. milestones delivers no
	// serial events; text delivers the lab's escaped text.
	public RunHandle Run(string device, string checksPath = null, int? timeoutSeconds = null, string serialMode = "hex", string platform = null)
	{
		var line = $"run device={Channel.Quote(device)} serial={serialMode}"
			+ (checksPath == null ? "" : $" checks={Channel.Quote(checksPath)}")
			+ (timeoutSeconds == null ? "" : $" timeout={timeoutSeconds}")
			+ (platform == null ? "" : $" platform={Channel.Quote(platform)}");

		// The handle is registered (as this device's pending
		// run) before the command goes out: a guest that exits
		// immediately, or serial that arrives ahead of the
		// started line, is adopted by the pump's handlers
		// rather than discarded.
		var handle = new RunHandle(device, null);

		lock (runsLock)
			pendingRuns[device] = handle;

		try
		{
			var lines = transport.Transact(line);
			EnsureOk(lines);
			handle.Bind(PairsOf(lines[^1])["run"]);
		}
		catch
		{
			lock (runsLock)
				pendingRuns.Remove(device);

			throw;
		}

		lock (runsLock)
		{
			pendingRuns.Remove(device);

			// A handle the pump adopted and completed while the
			// started response was still in flight is done:
			// re-registering it would leave a stale entry in
			// activeRuns for the rest of the client's life.
			if (handle.Id != null && !handle.Completion.IsCompleted)
				activeRuns[handle.Id] = handle;
		}

		return handle;
	}

	public RunResult RunAndWait(string device, string checksPath = null, int? timeoutSeconds = null, string serialMode = "hex")
		=> Run(device, checksPath, timeoutSeconds, serialMode).Completion.GetAwaiter().GetResult();

	public void Abort(string device = null, string runId = null)
		=> Command(runId != null ? $"abort run={runId}" : $"abort device={Channel.Quote(device)}");

	public IReadOnlyList<RunRecord> ListRuns(string device = null)
	{
		var lines = Command("list runs" + (device == null ? "" : $" device={Channel.Quote(device)}"));
		var runs = new List<RunRecord>();

		foreach (var row in ReplyData(lines))
		{
			runs.Add(new RunRecord(
				row.TryGetValue("device", out var name) ? name : "",
				row.TryGetValue("run", out var run) ? run : "",
				row.TryGetValue("result", out var result) ? result : "",
				row.TryGetValue("started", out var started) ? started : ""));
		}

		return runs;
	}

	public IReadOnlyList<string> ShowRun(string device, string runId = null)
	{
		var lines = Command($"show run device={Channel.Quote(device)}" + (runId == null ? "" : $" run={runId}"));
		var record = new List<string>();

		foreach (var line in lines)
		{
			if (line.StartsWith("# "))
				record.Add(line[2..]);
		}

		return record;
	}

	// --- device control ----------------------------------------------

	public void Power(string device, string action)
		=> Command($"power device={Channel.Quote(device)} {action}");

	public void SetPowerOff(string device, double? seconds)
		=> Command($"power device={Channel.Quote(device)} off {seconds?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none"}");

	public void OnDisconnect(string device, string policy)
		=> Command($"on-disconnect device={Channel.Quote(device)} {Channel.Quote(policy)}");

	// A null device means the session's selected target.
	public void SetActivity(string device, string status, string description = null)
	{
		ArgumentNullException.ThrowIfNull(status);

		// A line break would end the command and start another.
		if (status.AsSpan().IndexOfAny('\r', '\n') >= 0 || description?.AsSpan().IndexOfAny('\r', '\n') >= 0)
			throw new LabException("bad-value", "An activity status and description are single lines.");

		Command("activity" + (device == null ? "" : $" device={Channel.Quote(device)}") + $" status={Channel.Quote(status)}"
			+ (description == null ? "" : $" description={DeviceActivity.QuoteText(description)}"));
	}

	public void ClearActivity(string device)
		=> Command("activity" + (device == null ? "" : $" device={Channel.Quote(device)}") + " clear");

	public string PowerStatus(string device)
	{
		foreach (var row in ReplyData(Command($"power device={Channel.Quote(device)} status")))
		{
			if (row.TryGetValue("power", out var power))
				return power;
		}

		return "unknown";
	}

	public void Wake(string device) => Command($"wake device={Channel.Quote(device)}");

	public void Reset(string device) => Command($"reset device={Channel.Quote(device)}");

	public void GuestReboot(string device) => Command($"reboot device={Channel.Quote(device)}");

	public void GuestShutdown(string device, int? timeoutSeconds = null)
		=> Command($"shutdown device={Channel.Quote(device)}" + (timeoutSeconds == null ? "" : $" timeout={timeoutSeconds}"));

	public void Follow(string device, bool on = true)
		=> Command($"{(on ? "follow" : "unfollow")} device={Channel.Quote(device)}");

	public void SetSerialMode(string device, string mode)
		=> Command($"serial device={Channel.Quote(device)} mode={mode}");

	// Sets the device's boot parameters for its lab boots; an
	// empty string clears them.
	public void BootOptions(string device, string options)
		=> Command($"boot-options device={Channel.Quote(device)} {options}");

	public void Send(string device, string text)
		=> Command($"send device={Channel.Quote(device)} {text}");

	// The QMP channel: a human-monitor command, answered with
	// the monitor's own reply (spec 11.5). The lab interprets
	// none of it; neither does this surface.
	public string Qmp(string device, string monitorCommand)
	{
		var lines = Command($"qmp device={Channel.Quote(device)} {monitorCommand}");
		var reply = new List<string>();

		foreach (var line in lines)
		{
			if (line.StartsWith("# "))
				reply.Add(line[2..]);
		}

		return string.Join("\n", reply);
	}

	public IReadOnlyList<string> LogTail(int lines = 50)
	{
		var tail = new List<string>();

		foreach (var line in Command($"log lines={lines}"))
		{
			if (line.StartsWith("# "))
				tail.Add(line[2..]);
		}

		return tail;
	}

	public void ShutdownLab() => Command("shutdown");

	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}

	protected virtual void Dispose(bool disposing)
	{
		if (disposing)
			transport.Dispose();
	}
}
