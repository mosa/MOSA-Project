// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Tool.Lab;
using Mosa.Utility.Lab;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class InteractiveConsoleTests
{
	private static readonly string[] Devices =
	{
		"# device=alpha mac=02:00:00:00:00:01 kind=physical state=running image=mosa-x64 activity=Debugging",
		"# device=bravo mac=02:00:00:00:00:02 kind=physical state=free image=none",
		"# device=charlie mac=02:00:00:00:00:03 kind=physical state=leased image=none",
		"# device=delta mac=02:00:00:00:00:04 kind=physical state=disabled image=none",
		"OK devices=4",
	};

	private static ConsoleModel CreateModel(CommandHistory history = null)
	{
		var model = new ConsoleModel("localhost", 4100, history) { Connected = true, Instance = "abc" };

		model.ApplyDeviceList(Devices);
		model.EnsureSelection();
		return model;
	}

	private static ConsoleKeyInfo Key(ConsoleKey key) => new ConsoleKeyInfo('\0', key, false, false, false);

	private static ConsoleKeyInfo Char(char c, bool shift = false)
		=> new ConsoleKeyInfo(c, char.IsAsciiLetter(c) ? (ConsoleKey)char.ToUpperInvariant(c) : ConsoleKey.Oem2, shift, false, false);

	private static IReadOnlyList<string> Render(ConsoleModel model, int width = 100, int height = 24)
		=> ScreenModel.Render(model, width, height).Select(line => line.Text).ToList();

	[Theory]
	[InlineData(40, 10)]
	[InlineData(80, 24)]
	[InlineData(200, 60)]
	[InlineData(20, 5)]
	[InlineData(1, 1)]
	public void Layout_FitsTheTerminal(int width, int height)
	{
		var model = CreateModel();

		model.Serial.Append("1", new string('x', 500) + "\n");

		var screen = Render(model, width, height);

		Assert.Equal(height, screen.Count);
		Assert.All(screen, line => Assert.True(line.TrimEnd().Length <= width));
	}

	[Fact]
	public void Layout_PanesAreInOrder()
	{
		var model = CreateModel();

		model.Serial.Append("1", "hello serial\n");
		model.AddLog("lab said");

		var screen = Render(model);

		Assert.StartsWith("MOSA Lab — localhost:4100 · instance abc · ● connected", screen[0]);
		Assert.StartsWith("DEVICES — filter: all · 4 registered", screen[1]);
		Assert.Contains(screen, line => line.StartsWith("SERIAL — alpha · run 1 · live"));
		Assert.Contains("hello serial", screen);
		Assert.EndsWith("lab said", screen[^3]);
		Assert.Equal("", screen[^2]);
		Assert.StartsWith("[alpha] o on", screen[^1]);

		model.Connected = false;

		Assert.Contains("disconnected — retrying", Render(model)[0]);
	}

	[Fact]
	public void Layout_ActivityLineOnlyWhenSet()
	{
		var model = CreateModel();

		model.ApplyLine("* device=alpha activity status=Debugging description=\"chasing a crash\"");

		Assert.Single(Render(model), line => line.Trim() == "Debugging — chasing a crash");

		model.ApplyLine("* device=alpha activity=cleared");

		var screen = Render(model);

		Assert.DoesNotContain(screen, line => line.Contains("Debugging —"));
		Assert.Contains("bravo", screen[3]);
	}

	[Fact]
	public void Layout_TallListScrollsAroundSelectionWithCounts()
	{
		var model = new ConsoleModel("localhost", 4100);

		model.ApplyDeviceList(Enumerable.Range(0, 30).Select(i => $"# device=d{i:D2} state=free image=none"));
		model.EnsureSelection();
		model.MoveSelection(20);

		var screen = Render(model);

		Assert.Contains(screen, line => line.StartsWith("▸ d20"));
		Assert.Contains("above", screen[1]);
		Assert.Contains("below", screen[1]);
		Assert.Contains(screen, line => line.StartsWith("SERIAL — d20"));
	}

	[Fact]
	public void Filter_CyclesWithCounts()
	{
		var model = CreateModel();
		var headers = new List<string>();

		for (var i = 0; i < 5; i++)
		{
			model.CycleFilter(1);
			headers.Add(Render(model)[1]);
		}

		Assert.Equal(new[]
		{
			"DEVICES — filter: running · 1 of 4",
			"DEVICES — filter: leased · 1 of 4",
			"DEVICES — filter: free · 1 of 4",
			"DEVICES — filter: absent+disabled · 1 of 4",
			"DEVICES — filter: all · 4 registered",
		}, headers);
	}

	[Fact]
	public void Filter_MovesSelectionAndKeepsSerialWhenEmpty()
	{
		var model = CreateModel();

		model.CycleFilter(-1);

		Assert.Equal("delta", model.SelectedName);

		model.ApplyDeviceList(new[] { "# device=bravo state=free image=none" });

		Assert.Null(model.Selected);
		Assert.Equal("delta", model.SelectedName);
		Assert.Contains(Render(model), line => line.Trim() == "no devices");
		Assert.Contains(Render(model), line => line.StartsWith("SERIAL — delta"));
	}

	[Theory]
	[InlineData('o', "power device=alpha on")]
	[InlineData('f', "power device=alpha off")]
	[InlineData('c', "power device=alpha cycle")]
	[InlineData('w', "wake device=alpha")]
	[InlineData('d', "shutdown device=alpha")]
	[InlineData('b', "reboot device=alpha")]
	[InlineData('x', "reset device=alpha")]
	[InlineData('r', "run device=alpha")]
	[InlineData('a', "abort device=alpha")]
	public void Keys_SendCommandsForTheSelectedDevice(char key, string command)
	{
		var action = new KeyDispatcher(CreateModel()).Dispatch(Char(key));

		Assert.Equal(new ConsoleAction(ConsoleActionKind.Send, command), action);
	}

	[Fact]
	public void Keys_EmptyListDoesNothingButNotes()
	{
		var model = new ConsoleModel("localhost", 4100);
		var keys = new KeyDispatcher(model);

		foreach (var key in "ofcwdbxra")
			Assert.Equal(ConsoleAction.None, keys.Dispatch(Char(key)));

		Assert.Equal(9, model.Log.Count);
		Assert.Equal(ConsoleActionKind.Refresh, keys.Dispatch(Char('s')).Kind);
	}

	[Fact]
	public void Keys_RunRepeatsTheLastRunOnTheDevice()
	{
		var keys = new KeyDispatcher(CreateModel());

		keys.RememberRun("alpha", "run timeout=30");

		Assert.Equal("run timeout=30 device=alpha", keys.Dispatch(Char('r')).Command);
	}

	[Fact]
	public void Keys_OnlyShiftQQuits()
	{
		var keys = new KeyDispatcher(CreateModel());

		Assert.Equal(ConsoleActionKind.None, keys.Dispatch(Char('q')).Kind);
		Assert.Equal(ConsoleActionKind.Quit, keys.Dispatch(Char('Q', true)).Kind);

		keys.Dispatch(Char('/'));

		Assert.Equal(ConsoleActionKind.None, keys.Dispatch(Char('Q', true)).Kind);
	}

	[Fact]
	public void Keys_ArrowsBelongToTheFocusedPane()
	{
		var model = CreateModel();
		var keys = new KeyDispatcher(model);

		keys.Dispatch(Key(ConsoleKey.DownArrow));

		Assert.Equal("bravo", model.SelectedName);

		keys.Dispatch(Key(ConsoleKey.End));

		Assert.Equal("delta", model.SelectedName);

		keys.Dispatch(Key(ConsoleKey.Home));
		model.Serial.Append(null, "1\n2\n3\n4\n");
		model.SerialPage = 2;
		keys.Dispatch(Key(ConsoleKey.Tab));
		keys.Dispatch(Key(ConsoleKey.UpArrow));
		keys.Dispatch(Key(ConsoleKey.RightArrow));

		Assert.Equal("alpha", model.SelectedName);
		Assert.False(model.Serial.Following);
		Assert.Equal(DeviceFilter.All, model.Filter);
		Assert.Equal(ConsoleAction.None, keys.Dispatch(Char('o')));

		keys.Dispatch(Key(ConsoleKey.End));

		Assert.True(model.Serial.Following);
	}

	[Fact]
	public void Scrollback_PausesCountsAndResumes()
	{
		var scrollback = new Scrollback();

		for (var i = 0; i < 20; i++)
			scrollback.Append("1", $"line {i}\n");

		scrollback.Scroll(-5, 10);

		Assert.False(scrollback.Following);
		Assert.Equal(14, scrollback.Bottom);

		scrollback.Append("1", "more\npartial");
		scrollback.Append("1", " line\n");

		Assert.Equal(2, scrollback.NewLines);
		Assert.Equal(14, scrollback.Bottom);
		Assert.Equal("partial line", scrollback[scrollback.Count - 1]);

		scrollback.Home(10);

		Assert.Equal(9, scrollback.Bottom);

		scrollback.Scroll(100, 10);

		Assert.True(scrollback.Following);
		Assert.Equal(0, scrollback.NewLines);
	}

	[Fact]
	public void Scrollback_NewRunReplacesAndShortOutputCannotPause()
	{
		var scrollback = new Scrollback();

		scrollback.Append("1", "old\r\n");
		scrollback.Scroll(-1, 10);

		Assert.True(scrollback.Following);

		scrollback.Append("2", "new\u001b\n");

		Assert.Equal(1, scrollback.Count);
		Assert.Equal("new\\x1B", scrollback[0]);
	}

	[Fact]
	public void CommandLine_EditsAndRecallsHistory()
	{
		var path = Path.Combine(Path.GetTempPath(), "mosa-lab-history-" + Guid.NewGuid().ToString("N"));

		try
		{
			var model = CreateModel(new CommandHistory(path));
			var keys = new KeyDispatcher(model);

			ConsoleAction Type(string text)
			{
				foreach (var c in text)
					keys.Dispatch(Char(c));

				return keys.Dispatch(Key(ConsoleKey.Enter));
			}

			Assert.Equal("status", Type("/status").Command);
			Assert.Equal("list devices", Type("/list devices").Command);
			Assert.False(model.Editor.IsOpen);

			keys.Dispatch(Char('/'));
			keys.Dispatch(Char('l'));
			keys.Dispatch(Key(ConsoleKey.UpArrow));
			keys.Dispatch(Key(ConsoleKey.UpArrow));

			Assert.Equal("status", model.Editor.Text);

			keys.Dispatch(Key(ConsoleKey.DownArrow));
			keys.Dispatch(Key(ConsoleKey.DownArrow));

			Assert.Equal("l", model.Editor.Text);

			keys.Dispatch(Key(ConsoleKey.UpArrow));
			keys.Dispatch(Key(ConsoleKey.Home));
			keys.Dispatch(Key(ConsoleKey.Delete));
			keys.Dispatch(Key(ConsoleKey.End));
			keys.Dispatch(Key(ConsoleKey.LeftArrow));
			keys.Dispatch(Key(ConsoleKey.Backspace));

			Assert.Equal("ist devics", model.Editor.Text);

			keys.Dispatch(Key(ConsoleKey.Escape));

			Assert.False(model.Editor.IsOpen);
			Assert.Equal(2, new CommandHistory(path).Count);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void Model_TracksRunsOwnershipAndVerdicts()
	{
		var model = CreateModel();

		model.MarkOwnRun("bravo", "7");

		Assert.Null(model.ApplyLine("* device=bravo run=7 stage=staging")?.Ending == true ? "ending" : null);
		Assert.Equal("running", model.Find("bravo").State);
		Assert.True(model.Find("bravo").OwnRun);

		model.ApplyLine("ERR run-failed device=bravo run=7 result=TIMEOUT stage=validating");

		Assert.Equal("failed", model.Find("bravo").State);

		var query = model.ApplyLine("* device=bravo run=8 stage=validating");

		Assert.Equal(new RunQuery("bravo", "8", true), query);
		Assert.False(model.Find("bravo").OwnRun);

		model.ApplyRunRecord("bravo", "8", new[] { "# run=8", "# result=PASS", "OK device=bravo run=8" });

		Assert.Equal("idle", model.Find("bravo").State);
	}

	[Fact]
	public void Model_ReconnectResetsSessionStateOnly()
	{
		var model = CreateModel();

		model.CycleFilter(1);
		model.ApplyLine("* device=alpha run=3 stage=booting");
		model.MarkOwnRun("alpha", "3");
		model.Serial.Append("3", "kept\n");
		model.Editor.Open();
		model.Editor.Insert('x');
		model.Editor.Execute();

		model.ResetForNewSession();

		var device = model.Find("alpha");

		Assert.Null(device.ActiveRun);
		Assert.Null(device.Activity);
		Assert.False(device.OwnRun);
		Assert.Equal("alpha", model.SelectedName);
		Assert.Equal(DeviceFilter.Running, model.Filter);
		Assert.Equal("kept", model.Serial[0]);

		model.ApplyLine("* device=alpha run=3 stage=capturing");

		Assert.False(device.OwnRun);
	}

	[Fact]
	public async Task Client_CompletesAReplyBeforeRaisingTheEventsThatFollowIt()
	{
		var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
		listener.Start();

		try
		{
			var server = Task.Run(() =>
			{
				var connection = listener.AcceptTcpClient();
				var stream = connection.GetStream();
				stream.Write("* lab ready instance=test\n"u8);
				new StreamReader(stream).ReadLine();
				stream.Write("OK status\n* device=alpha activity=cleared\n"u8);
				return connection;
			});

			using var client = new LabClient("127.0.0.1", ((System.Net.IPEndPoint)listener.LocalEndpoint).Port);
			var order = new System.Collections.Concurrent.ConcurrentQueue<string>();
			using var raised = new ManualResetEventSlim();

			client.LineReceived += line =>
			{
				order.Enqueue(line);
				raised.Set();
			};

			client.Execute("status", reply =>
			{
				// Give a wrongly ordered event every chance to overtake.
				Thread.Sleep(50);
				order.Enqueue(reply[^1]);
			});

			Assert.True(raised.Wait(TimeSpan.FromSeconds(10)));
			Assert.Equal(new[] { "OK status", "* device=alpha activity=cleared" }, order.ToArray());
			(await server).Dispose();
		}
		finally
		{
			listener.Stop();
		}
	}

	[Fact]
	public void Session_ShowsAnotherClientsActivityAndReconnects()
	{
		var home = Path.Combine(Path.GetTempPath(), "mosa-lab-console-" + Guid.NewGuid().ToString("N"));
		var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
		var port = host.BoundPort;
		var updates = new System.Collections.Concurrent.ConcurrentQueue<Action>();
		var model = new ConsoleModel("127.0.0.1", port);
		var keys = new KeyDispatcher(model);

		void Pump(Func<bool> done)
		{
			var deadline = DateTime.UtcNow.AddSeconds(20);

			while (!done())
			{
				Assert.True(DateTime.UtcNow < deadline, string.Join("\n", model.Log.Select(entry => entry.Text)));

				while (updates.TryDequeue(out var update))
					update();

				model.EnsureSelection();
				Thread.Sleep(10);
			}
		}

		try
		{
			using var other = new LabClient("127.0.0.1", port);

			other.Register("alpha", new Dictionary<string, string> { ["mac"] = "02:00:00:00:00:01" });

			using var session = new ConsoleSession(model, keys, updates.Enqueue);

			Assert.True(session.TryConnect());
			session.Start();
			Pump(() => model.Connected && model.Find("alpha") != null);
			session.Select(model.SelectedName);
			session.Send("status", model.SelectedName);
			Pump(() => model.Log.Any(entry => entry.Text == "OK status"));

			other.Select(null);
			session.Send("select none", model.SelectedName);
			Pump(() => model.Log.Any(entry => entry.Text == "OK selected=none"));

			other.SetActivity("alpha", "Testing", "from elsewhere");
			Pump(() => model.Find("alpha").ActivityDescription == "from elsewhere");

			other.ClearActivity("alpha");
			Pump(() => model.Find("alpha").Activity == null);

			host.Dispose();
			Pump(() => !model.Connected);

			host = LabHost.Start(new LabOptions(home, port, null, null, true));
			Pump(() => model.Connected && model.Log.Any(entry => entry.Text.StartsWith("reconnected")));
			Assert.Equal("alpha", model.SelectedName);
		}
		finally
		{
			host.Dispose();
			Directory.Delete(home, true);
		}
	}
}
