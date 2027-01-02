// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using Mosa.Utility.Lab;

namespace Mosa.Tool.Lab;

// The console's ordinary session with the lab, over LabClient.
// One worker thread issues every command; what comes back is
// posted to the thread that owns the model.
internal sealed class ConsoleSession : IDisposable
{
	private const int QueryAttempts = 5;

	private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(2);
	private static readonly TimeSpan QueryDelay = TimeSpan.FromSeconds(1);
	private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(2.5);

	private readonly ConsoleModel model;
	private readonly KeyDispatcher keys;
	private readonly Action<Action> post;
	private readonly BlockingCollection<Action> jobs = new BlockingCollection<Action>();
	private readonly List<(DateTime Due, RunQuery Query, int Attempt)> queries = new List<(DateTime, RunQuery, int)>();
	private readonly HashSet<string> followed = new HashSet<string>(StringComparer.Ordinal);
	private readonly HashSet<string> serialFailed = new HashSet<string>(StringComparer.Ordinal);

	private Thread worker;
	private volatile LabClient client;
	private volatile bool stopping;
	private volatile string desired;
	private volatile string serialSelected;
	private volatile string pendingLogSeed;
	private string applied;
	private bool synced;
	private bool refreshQueued;
	private DateTime nextRetry;
	private long lastRefresh;

	// The model is only touched from actions handed to post.
	public ConsoleSession(ConsoleModel model, KeyDispatcher keys, Action<Action> post)
	{
		this.model = model;
		this.keys = keys;
		this.post = post;
	}

	public bool TryConnect()
	{
		try
		{
			var next = Open();

			if (next.Greeting?.StartsWith("* lab ready ", StringComparison.Ordinal) != true)
			{
				next.Dispose();
				return false;
			}

			next.LineReceived += OnLine;
			next.BlockReceived += OnBlock;
			client = next;
			synced = false;

			_ = next.Closed.ContinueWith(_ => Enqueue(() => Lost(next)), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
			return true;
		}
		catch (Exception exception) when (exception is SocketException or IOException)
		{
			return false;
		}
	}

	// IPv4 is assumed: "localhost" resolves to IPv6 first, which costs seconds.
	private LabClient Open()
		=> new LabClient(string.Equals(model.Host, "localhost", StringComparison.OrdinalIgnoreCase) ? "127.0.0.1" : model.Host, model.Port);

	public void Start()
	{
		worker = new Thread(Work) { IsBackground = true, Name = "InteractiveConsole" };
		worker.Start();
	}

	public void Select(string device)
	{
		desired = device;
		Enqueue(() =>
		{
			if (client != null)
				ApplySelection();
		});
	}

	public void Refresh() => Enqueue(() =>
	{
		if (EnsureConnected())
		{
			followed.ExceptWith(serialFailed);
			serialFailed.Clear();
			Reload();
			ApplySelection();
		}
		else
		{
			PostLog("ERR not-connected", ScreenColor.Red);
		}
	});

	public void Send(string line, string device) => Enqueue(() => Execute(line, device));

	public void Clone(string source) => Enqueue(() => ExecuteClone(source));

	private void Enqueue(Action job)
	{
		if (!stopping)
			jobs.Add(job);
	}

	private void Work()
	{
		while (!stopping)
		{
			if (client != null && !synced)
				Guard(Sync);

			if (client != null && synced && Stopwatch.GetElapsedTime(lastRefresh) >= RefreshInterval)
				Guard(() => Reload());

			if (jobs.TryTake(out var job, 100))
				Guard(job);

			if (client == null && DateTime.UtcNow >= nextRetry)
			{
				nextRetry = DateTime.UtcNow + RetryInterval;
				TryConnect();
			}

			RunDueQueries();
		}
	}

	private void Guard(Action job)
	{
		var current = client;

		try
		{
			job();
		}
		catch (Exception exception) when (exception is IOException or ObjectDisposedException)
		{
			Lost(current);
		}
		catch (LabException exception)
		{
			PostLog($"ERR {exception.Code} {exception.Message}", ScreenColor.Red);
		}
	}

	private void Lost(LabClient lost)
	{
		if (lost == null || lost != client || stopping)
			return;

		client = null;
		applied = null;
		serialSelected = null;
		pendingLogSeed = null;
		queries.Clear();
		followed.Clear();
		serialFailed.Clear();
		lost.Dispose();
		nextRetry = DateTime.UtcNow + RetryInterval;

		post(() =>
		{
			model.Connected = false;
			model.AddLog("disconnected from the lab; retrying", ScreenColor.Yellow);
		});
	}

	private bool EnsureConnected()
	{
		if (client == null && !TryConnect())
			return false;

		if (!synced)
			Sync();

		return true;
	}

	// Builds the picture for a new session.
	private void Sync()
	{
		var greeting = ConsoleModel.PairsOf(client.Greeting[2..]);
		var instance = greeting.GetValueOrDefault("instance") ?? "?";

		followed.Clear();
		serialFailed.Clear();
		serialSelected = null;
		pendingLogSeed = null;
		applied = null;

		post(() =>
		{
			var reconnected = model.Instance != "?";

			model.ResetForNewSession();
			model.Instance = instance;
			model.Connected = true;

			if (reconnected)
				model.AddLog("reconnected: this is a new session; leases were not retained", ScreenColor.Yellow);
		});

		Reload(true);
		ApplySelection();
		synced = true;
	}

	private void Reload(bool allRuns = false)
	{
		lastRefresh = Stopwatch.GetTimestamp();

		// Snapshots are posted as they arrive, so that a later event
		// is never overwritten by an older reply.
		var list = client.Execute("list devices", reply => ApplySnapshot(reply, model.ApplyDeviceList));

		if (list[^1].StartsWith("ERR", StringComparison.Ordinal))
			return;

		var rows = list.Where(line => line.StartsWith("# ", StringComparison.Ordinal))
			.Select(line => ConsoleModel.PairsOf(line[2..]))
			.Where(row => row.ContainsKey("device"))
			.ToList();

		if (allRuns || rows.Any(row => row.GetValueOrDefault("state") == "running"))
		{
			client.Execute("list runs owner=any", reply => ApplySnapshot(reply, model.ApplyRuns));
		}

		foreach (var row in rows)
		{
			var name = row["device"];

			if (followed.Contains(name))
				continue;

			var device = "device=" + Channel.Quote(name);

			Show(name);
			var serial = client.Execute($"serial {device} mode=milestones");

			if (serial[^1].StartsWith("ERR", StringComparison.Ordinal))
			{
				serialFailed.Add(name);
				PostLog(serial[^1], ScreenColor.Red);
				continue;
			}

			var follow = client.Execute($"follow {device}");

			if (follow[^1].StartsWith("ERR", StringComparison.Ordinal))
			{
				PostLog(follow[^1], ScreenColor.Red);
				continue;
			}

			if (row.GetValueOrDefault("kind") == "virtual-qemu")
			{
				client.Execute($"power {device} status", reply =>
				{
					if (reply[^1].StartsWith("ERR", StringComparison.Ordinal))
						PostLog(reply[^1], ScreenColor.Red);
					else
						post(() => model.ApplyPowerStatus(name, reply));
				});
			}

			followed.Add(name);
			serialFailed.Remove(name);
		}

		client.Execute("status", reply => ApplySnapshot(reply, model.ApplyStatus));
	}

	private void ApplySnapshot(IReadOnlyList<string> reply, Action<IEnumerable<string>> apply)
	{
		if (reply[^1].StartsWith("ERR", StringComparison.Ordinal))
			PostLog(reply[^1], ScreenColor.Red);
		else
			post(() => apply(reply));
	}

	private void Show(string name) => client.Execute("show device=" + Channel.Quote(name), reply =>
	{
		if (reply[^1].StartsWith("OK", StringComparison.Ordinal))
			post(() => model.ApplyShow(name, reply));
	});

	private void ApplySelection()
	{
		var name = desired;

		if (name != null && name != applied)
		{
			var reply = client.Execute($"select {Channel.Quote(name)}");

			if (reply[^1].StartsWith("ERR", StringComparison.Ordinal))
			{
				PostLog(reply[^1], ScreenColor.Red);
				return;
			}

			applied = name;
		}

		if (name == serialSelected)
			return;

		var previous = serialSelected;
		serialSelected = null;

		if (previous != null && followed.Contains(previous) && !SetSerialMode(previous, "milestones"))
			return;

		if (name == null || !followed.Contains(name))
			return;

		SeedSerialLog(name);
		serialSelected = name;

		if (!SetSerialMode(name, "text"))
		{
			serialSelected = null;
			serialFailed.Add(name);
			return;
		}

		serialFailed.Remove(name);
	}

	private bool SetSerialMode(string name, string mode)
	{
		var device = "device=" + Channel.Quote(name);
		var reply = client.Execute($"serial {device} mode={mode}");

		if (reply[^1].StartsWith("ERR", StringComparison.Ordinal))
		{
			PostLog(reply[^1], ScreenColor.Red);
			return false;
		}

		return true;
	}

	private void SeedSerialLog(string name)
	{
		pendingLogSeed = name;
		var reply = client.Execute($"log device={Channel.Quote(name)}");

		if (reply[^1].StartsWith("ERR", StringComparison.Ordinal))
		{
			pendingLogSeed = null;

			if (!reply[^1].StartsWith("ERR unknown-run", StringComparison.Ordinal))
				PostLog(reply[^1], ScreenColor.Red);
		}
		else if (pendingLogSeed == name)
		{
			pendingLogSeed = null;
			PostLog($"ERR log for {name} completed without a serial data block", ScreenColor.Red);
		}
	}

	private void Execute(string line, string selected)
	{
		post(() => model.AddLog("> " + line));

		var tokens = Channel.Split(line);

		// An upload needs data blocks this console cannot supply; the lab would wait for them.
		if (tokens.Any(token => token.StartsWith("image=@upload", StringComparison.Ordinal)))
		{
			PostLog("ERR uploads are not available from the interactive console", ScreenColor.Red);
			return;
		}

		if (!EnsureConnected())
		{
			PostLog("ERR not-connected", ScreenColor.Red);
			return;
		}

		client.Execute(line, reply => post(() => ApplyReply(line, tokens, selected, reply)));

		Reload();
	}

	private void ExecuteClone(string source)
	{
		if (!EnsureConnected())
		{
			PostLog("ERR not-connected", ScreenColor.Red);
			return;
		}

		var taken = client.Execute("list devices")
			.Where(line => line.StartsWith("# ", StringComparison.Ordinal))
			.Select(line => ConsoleModel.PairsOf(line[2..]).GetValueOrDefault("device"))
			.ToHashSet(StringComparer.Ordinal);

		CloneNaming.Clone(source, taken, line =>
		{
			post(() => model.AddLog("> " + line));
			var reply = client.Execute(line, lines => post(() => ApplyReply(line, Channel.Split(line), source, lines)));
			return reply[^1];
		});

		Reload();
	}

	private void ApplyReply(string line, List<string> tokens, string selected, IReadOnlyList<string> reply)
	{
		foreach (var text in reply)
		{
			// Events interleaved with the reply arrive on their own.
			if (text.StartsWith("* ", StringComparison.Ordinal))
				continue;

			var pairs = ConsoleModel.PairsOf(text);
			var deviceName = pairs.GetValueOrDefault("device");
			var color = text.StartsWith("ERR", StringComparison.Ordinal)
				? ScreenColor.Red
				: text == "OK" || text.StartsWith("OK ", StringComparison.Ordinal) ? ScreenColor.Green : ScreenColor.Default;
			model.AddLog(text, color, deviceName);

			if (!text.StartsWith("OK ", StringComparison.Ordinal))
				continue;

			if (tokens[0] == "run" && text.EndsWith(" started", StringComparison.Ordinal)
				&& pairs.TryGetValue("device", out var name) && pairs.TryGetValue("run", out var run))
			{
				model.MarkOwnRun(name, run);
				keys.RememberRun(name, line);
			}
			else if (tokens[0] == "select" && pairs.TryGetValue("selected", out var target) && model.Find(target) is { } device && device.Name != selected)
			{
				model.Select(device.Name);
			}
		}
	}

	private void OnLine(string line) => post(() =>
	{
		var query = model.ApplyLine(line);
		var verdict = !line.StartsWith("* ", StringComparison.Ordinal);
		var pairs = ConsoleModel.PairsOf(verdict ? line : line[2..]);
		var name = pairs.GetValueOrDefault("device");

		if (query != null)
			Enqueue(() => queries.Add((DateTime.UtcNow + QueryDelay, query, 1)));

		if (!verdict && name != null && line.Contains(" device-changed ", StringComparison.Ordinal))
		{
			var change = pairs.GetValueOrDefault("change");
			Enqueue(() => DeviceChanged(name, change));
			return;
		}

		// Verdicts change leases, and an unknown name is a new registration.
		if ((verdict || (name != null && model.Find(name) == null)) && !refreshQueued)
		{
			refreshQueued = true;
			Enqueue(() =>
			{
				refreshQueued = false;

				if (client != null)
					Reload();
			});
		}
	});

	private void DeviceChanged(string name, string change)
	{
		// A replacement or configuration change may require serial setup again.
		if (change is "registered" or "unregistered" or "config")
		{
			followed.Remove(name);
			serialFailed.Remove(name);

			if (serialSelected == name)
				serialSelected = null;

			if (pendingLogSeed == name)
				pendingLogSeed = null;

			if (applied == name && change is ("registered" or "unregistered"))
				applied = null;
		}

		if (change == "unregistered")
			post(() => model.DropScrollback(name));

		if (client == null)
			return;

		Reload();

		if (desired != null && followed.Contains(desired))
			ApplySelection();
	}

	private void RunDueQueries()
	{
		for (var i = 0; i < queries.Count && client != null; i++)
		{
			var (due, query, attempt) = queries[i];

			if (due > DateTime.UtcNow)
				continue;

			queries.RemoveAt(i--);

			Guard(() =>
			{
				var record = client.Execute($"show run device={Channel.Quote(query.Device)} run={query.Run}",
					reply => post(() => model.ApplyRunRecord(query.Device, query.Run, reply)));
				var finished = record.Any(line => line.StartsWith("# result=", StringComparison.Ordinal));

				if (finished)
					Reload();
				else if (query.Ending && attempt < QueryAttempts)
					queries.Add((DateTime.UtcNow + QueryDelay, query, attempt + 1));

				if (!query.Ending)
					Show(query.Device);
			});
		}
	}

	private void OnBlock(DataBlock block)
	{
		if (block.Kind == "log" && block.Device != null)
		{
			if (pendingLogSeed != block.Device)
				return;

			pendingLogSeed = null;
			var text = EscapeSerial(block.Payload);

			post(() =>
			{
				if (model.SelectedName == block.Device)
					model.ScrollbackFor(block.Device).Replace(block.Run, text);
			});
			return;
		}

		if (block.Kind != "serial" || block.Device == null || block.Device != serialSelected)
			return;

		var payload = block.Payload;

		if (block.Format == "hex")
			payload = Convert.FromHexString(Encoding.ASCII.GetString(payload));

		var serialText = Encoding.UTF8.GetString(payload);

		post(() =>
		{
			if (model.SelectedName == block.Device && model.Find(block.Device) is { } device)
				model.ScrollbackFor(device.Name).Append(block.Run, serialText);
		});
	}

	private static string EscapeSerial(byte[] payload)
	{
		var builder = new StringBuilder(payload.Length);

		foreach (var value in payload)
		{
			if (value is >= 0x20 and < 0x7F || value is (byte)'\n' or (byte)'\r' or (byte)'\t')
				builder.Append((char)value);
			else
				builder.Append($"\\x{value:X2}");
		}

		return builder.ToString();
	}

	private void PostLog(string text, ScreenColor color) => post(() => model.AddLog(text, color));

	public void Dispose()
	{
		stopping = true;

		// Closing the connection releases a worker waiting on a reply.
		client?.Dispose();

		// A worker stuck in a connect attempt still needs the queue.
		if (worker?.Join(TimeSpan.FromSeconds(2)) != false)
			jobs.Dispose();

		client = null;
	}
}
