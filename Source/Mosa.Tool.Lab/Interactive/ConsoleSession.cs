// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Concurrent;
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

	private readonly ConsoleModel model;
	private readonly KeyDispatcher keys;
	private readonly Action<Action> post;
	private readonly BlockingCollection<Action> jobs = new BlockingCollection<Action>();
	private readonly List<(DateTime Due, RunQuery Query, int Attempt)> queries = new List<(DateTime, RunQuery, int)>();
	private readonly HashSet<string> followed = new HashSet<string>(StringComparer.Ordinal);

	private Thread worker;
	private volatile LabClient client;
	private volatile bool stopping;
	private volatile string desired;
	private string applied;
	private DataBlock seed;
	private bool synced;
	private bool refreshQueued;
	private DateTime nextRetry;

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
			Reload();
		else
			PostLog("ERR not-connected", ScreenColor.Red);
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
		queries.Clear();
		followed.Clear();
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
		// Snapshots are posted as they arrive, so that a later event
		// is never overwritten by an older reply.
		var list = client.Execute("list devices", reply => post(() => model.ApplyDeviceList(reply)));
		client.Execute("status", reply => post(() => model.ApplyStatus(reply)));

		var rows = list.Where(line => line.StartsWith("# ", StringComparison.Ordinal))
			.Select(line => ConsoleModel.PairsOf(line[2..]))
			.Where(row => row.ContainsKey("device"))
			.ToList();

		if (allRuns || rows.Any(row => row.GetValueOrDefault("state") == "running"))
		{
			client.Execute("list runs owner=any", reply => post(() => model.ApplyRuns(reply)));
		}

		foreach (var row in rows)
		{
			var name = row["device"];

			if (!followed.Add(name))
				continue;

			var device = "device=" + Channel.Quote(name);

			Show(name);
			client.Execute($"follow {device}");
			client.Execute($"serial {device} mode={(name == applied ? "text" : "milestones")}");
		}
	}

	private void Show(string name) => client.Execute("show device=" + Channel.Quote(name), reply =>
	{
		if (reply[^1].StartsWith("OK", StringComparison.Ordinal))
			post(() => model.ApplyShow(name, reply));
	});

	private void ApplySelection()
	{
		var name = desired;

		if (name == null || name == applied)
			return;

		if (applied != null)
			client.Execute($"serial device={Channel.Quote(applied)} mode=milestones");

		var device = "device=" + Channel.Quote(name);

		client.Execute($"select {Channel.Quote(name)}");
		client.Execute($"serial {device} mode=text");
		applied = name;

		seed = null;
		client.Execute($"log {device}", reply =>
		{
			var block = seed;

			if (block == null)
				return;

			var run = block.Run ?? ConsoleModel.PairsOf(reply[^1]).GetValueOrDefault("run");
			var text = Encoding.UTF8.GetString(block.Payload);

			post(() => model.ScrollbackFor(name).Replace(run, text));
		});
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

			model.AddLog(text, text.StartsWith("ERR", StringComparison.Ordinal) ? ScreenColor.Red : ScreenColor.Default);

			if (!text.StartsWith("OK ", StringComparison.Ordinal))
				continue;

			var pairs = ConsoleModel.PairsOf(text);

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
		// A replaced or removed device takes its follow and serial mode with it.
		if (change is "registered" or "unregistered")
		{
			followed.Remove(name);

			if (applied == name)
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
		if (block.Kind == "log")
		{
			seed = block;
			return;
		}

		if (block.Kind != "serial" || block.Device == null)
			return;

		var payload = block.Payload;

		if (block.Format == "hex")
			payload = Convert.FromHexString(Encoding.ASCII.GetString(payload));

		var text = Encoding.UTF8.GetString(payload);

		post(() =>
		{
			if (model.Find(block.Device) is { } device)
				model.ScrollbackFor(device.Name).Append(block.Run, text);
		});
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
