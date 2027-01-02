// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.TestSupport;
using Mosa.Tool.Lab;
using Mosa.Utility.Lab;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.Lab.xUnit;

public sealed class InteractiveConsoleTests : IDisposable
{
	private readonly SocketTestSession sockets;

	public InteractiveConsoleTests(ITestOutputHelper output) => sockets = new SocketTestSession(output.WriteLine);

	public void Dispose() => sockets.DisposeAsync().AsTask().GetAwaiter().GetResult();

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

		var rendered = ScreenModel.Render(model, 100, 24);
		var screen = rendered.Select(line => line.Text).ToList();

		Assert.StartsWith("MOSA Lab — localhost:4100 · instance abc · ● connected", screen[0]);
		Assert.StartsWith("DEVICES — filter: all · 4 registered", screen[1]);
		var serialHeader = screen.FindIndex(line => line.StartsWith("SERIAL — alpha · run 1 · live"));
		var logLine = screen.FindIndex(line => line.EndsWith("lab said", StringComparison.Ordinal));
		var separators = rendered.Select((line, index) => (line, index))
			.Where(item => item.line.Text == new string('=', 100))
			.ToList();
		Assert.True(serialHeader > 0);
		Assert.Equal(2, separators.Count);
		Assert.True(separators[0].index < serialHeader);
		Assert.True(separators[1].index > serialHeader && separators[1].index < logLine);
		Assert.All(separators, item => Assert.All(item.line.Spans, span => Assert.Equal(ScreenColor.Green, span.Color)));
		Assert.Contains("hello serial", screen);
		Assert.True(logLine > 0);
		Assert.EndsWith("lab said", screen[^3]);
		Assert.Equal("", screen[^2]);
		Assert.StartsWith("alpha", screen[^1]);
		Assert.StartsWith("alpha", Render(model, 80)[^1]);

		model.Connected = false;

		Assert.Contains("disconnected — retrying", Render(model)[0]);
	}

	[Fact]
	public void KeyStrip_ShowsEveryShortcutAndKeepsTheSelectedNamePlainBlue()
	{
		var model = new ConsoleModel("localhost", 4100);
		model.ApplyDeviceList(new[] { "# device=kernel-x64-core2 state=free image=none" });
		model.EnsureSelection();

		var strip = ScreenModel.Render(model, 200, 24)[^1];

		Assert.Equal("kernel-x64-core2 on off cycle clone wake shutdown reboot x:Reset run abort refresh quit ?:Help /:Command Tab:Pane", strip.Text);
		var name = Assert.Single(strip.Spans, span => span.Text == "kernel-x64-core2");
		Assert.Equal(ScreenColor.Cyan, name.Color);
		Assert.False(name.Bright);
		Assert.Contains(strip.Spans, span => span.Text == "o" && span.Color == ScreenColor.Dim && span.Bright);
		Assert.Contains(strip.Spans, span => span.Text == "f" && span.Color == ScreenColor.Dim && span.Bright);
		Assert.Contains(strip.Spans, span => span.Text == "c" && span.Color == ScreenColor.Dim && span.Bright);
		Assert.Contains(strip.Spans, span => span.Text == "r" && span.Color == ScreenColor.Dim && span.Bright);
		Assert.Contains(strip.Spans, span => span.Text == "q" && span.Color == ScreenColor.Dim && span.Bright);
	}

	[Fact]
	public void KeyStrip_UsesOnlyActionWordsOrKeyActionFormForDeviceKeys()
	{
		var model = new ConsoleModel("localhost", 4100);
		model.ApplyDeviceList(new[] { "# device=optiplex-780 state=free image=none" });
		model.EnsureSelection();

		var strip = ScreenModel.Render(model, 200, 24)[^1];

		Assert.Equal("optiplex-780 on off cycle clone wake shutdown reboot x:Reset run abort refresh quit ?:Help /:Command Tab:Pane", strip.Text);
		var name = Assert.Single(strip.Spans, span => span.Text == "optiplex-780");
		Assert.Equal(ScreenColor.Cyan, name.Color);
		Assert.False(name.Bright);
		Assert.Contains(strip.Spans, span => span.Text == "x" && span.Color == ScreenColor.Yellow && span.Bright);
	}

	[Fact]
	public void KeyStrip_ANameWithoutMatchingLettersStillShowsTheFullShortcutList()
	{
		var model = new ConsoleModel("localhost", 4100);
		model.ApplyDeviceList(new[] { "# device=qemu-01 state=free image=none" });
		model.EnsureSelection();

		var strip = ScreenModel.Render(model, 200, 24)[^1];

		Assert.Equal("qemu-01 on off cycle clone wake shutdown reboot x:Reset run abort refresh quit ?:Help /:Command Tab:Pane", strip.Text);
		Assert.Contains(strip.Spans, span => span.Text == "x" && span.Color == ScreenColor.Yellow && span.Bright);
	}

	[Fact]
	public void KeyStrip_WithoutSelectionShowsOnlyGlobalKeys()
	{
		var strip = ScreenModel.Render(new ConsoleModel("localhost", 4100), 100, 24)[^1];

		Assert.Equal("quit ?:Help /:Command Tab:Pane", strip.Text);
		Assert.Contains(strip.Spans, span => span.Text == "q" && span.Bright);
	}

	[Fact]
	public void Serial_ColorsGuestLevelMarkersAndLeavesUnmarkedTextDefault()
	{
		var model = CreateModel();
		model.Serial.Append("1", "M1 T trace\nM1 D debug\nM1 I info\nM1 W warning\nM1 E error\nunmarked\n");
		var lines = ScreenModel.Render(model, 100, 30);

		ScreenLine FindLine(string prefix) => Assert.Single(lines, line => line.Text.StartsWith(prefix, StringComparison.Ordinal));

		var trace = FindLine("M1 T");
		Assert.Equal(ScreenColor.Blue, trace.Spans[0].Color);
		Assert.Equal((" trace", ScreenColor.Dim), (trace.Spans[1].Text, trace.Spans[1].Color));

		var debug = FindLine("M1 D");
		Assert.Equal(ScreenColor.Blue, debug.Spans[0].Color);
		Assert.Equal(ScreenColor.Default, debug.Spans[1].Color);

		var information = FindLine("M1 I");
		Assert.Equal(ScreenColor.Green, information.Spans[0].Color);
		Assert.True(information.Spans[1].Bright);

		var warning = FindLine("M1 W");
		Assert.Equal((ScreenColor.Yellow, ScreenColor.Yellow), (warning.Spans[0].Color, warning.Spans[1].Color));

		var error = FindLine("M1 E");
		Assert.Equal((ScreenColor.Red, ScreenColor.Red), (error.Spans[0].Color, error.Spans[1].Color));

		var plain = FindLine("unmarked");
		Assert.Equal(ScreenColor.Default, Assert.Single(plain.Spans).Color);
	}

	[Fact]
	public void DeviceRows_UseFixedStateAndDurationColumns()
	{
		var since = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
		var model = new ConsoleModel("localhost", 4100)
		{
			Clock = () => since.AddSeconds(62),
		};
		model.ApplyDeviceList(new[]
		{
			"# device=off state=free image=off.img",
			$"# device=starting state=free image=starting.img power-stage=starting power-since={since:O}",
		});
		model.ApplyStatus(new[]
		{
			"# device=off state=free power=off",
			$"# device=starting state=free power=starting power-since={since:O}",
		});
		model.EnsureSelection();

		var lines = ScreenModel.Render(model, 120, 24);
		var off = Assert.Single(lines, line => line.Text.Contains("off.img", StringComparison.Ordinal));
		var starting = Assert.Single(lines, line => line.Text.Contains("starting.img", StringComparison.Ordinal));

		Assert.Equal("off     ", off.Spans[1].Text);
		Assert.Equal("starting", starting.Spans[1].Text);
		Assert.Equal(8, off.Spans[1].Text.Length);
		Assert.Equal(8, starting.Spans[1].Text.Length);
		Assert.Equal("     ", off.Spans[3].Text);
		Assert.Equal("1m 2s", starting.Spans[3].Text);
		Assert.Equal(ScreenColor.Yellow, starting.Spans[3].Color);
		Assert.Equal(off.Text.IndexOf("off.img", StringComparison.Ordinal), starting.Text.IndexOf("starting.img", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(5, "5s")]
	[InlineData(62, "1m 2s")]
	[InlineData(3840, "1h 4m")]
	[InlineData(93600, "1d 2h")]
	public void DeviceRows_FormatPowerDurationAtEachRangeBoundary(int seconds, string expected)
	{
		var since = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
		var model = new ConsoleModel("localhost", 4100)
		{
			Clock = () => since.AddSeconds(seconds),
		};
		model.ApplyDeviceList(new[] { $"# device=bench state=free power-stage=on power-since={since:O}" });
		model.EnsureSelection();

		var line = Assert.Single(ScreenModel.Render(model, 100, 24), item => item.Text.StartsWith("▸ bench", StringComparison.Ordinal));

		Assert.Contains(expected, line.Text);
	}

	[Fact]
	public void Serial_LiveAndPausedIndicatorsUseSpecifiedColors()
	{
		var model = CreateModel();
		model.Serial.Append("1", "first\nsecond\n");
		var header = ScreenModel.Render(model, 100, 24).Single(line => line.Text.StartsWith("SERIAL —", StringComparison.Ordinal));

		Assert.Equal((ScreenColor.Green, true), (header.Spans[1].Color, header.Spans[1].Bright));

		model.Serial.Scroll(-1, 1);
		header = ScreenModel.Render(model, 100, 24).Single(line => line.Text.StartsWith("SERIAL —", StringComparison.Ordinal));

		Assert.Equal(ScreenColor.Yellow, header.Spans[1].Color);
		Assert.False(header.Spans[1].Bright);
	}

	[Fact]
	public void ScreenColors_ImagesDeviceNamesAndRepliesUseTheirSemanticColors()
	{
		var model = CreateModel();
		model.ApplyLine("* device=alpha power=on");
		model.ApplyLine("OK status");
		model.ApplyLine("ERR failed");

		var screen = ScreenModel.Render(model, 100, 24);
		var device = screen.Single(line => line.Text.StartsWith("▸ alpha", StringComparison.Ordinal));
		var deviceLog = screen.Single(line => line.Text.EndsWith("alpha: power=on", StringComparison.Ordinal));
		var okLog = screen.Single(line => line.Text.EndsWith("OK status", StringComparison.Ordinal));
		var errorLog = screen.Single(line => line.Text.EndsWith("ERR failed", StringComparison.Ordinal));

		Assert.Equal(ScreenColor.Cyan, device.Spans.Single(span => span.Text == "mosa-x64").Color);
		Assert.Equal(ScreenColor.Cyan, deviceLog.Spans.Single(span => span.Text == "alpha").Color);
		Assert.Equal(ScreenColor.Green, okLog.Spans[^1].Color);
		Assert.Equal(ScreenColor.Red, errorLog.Spans[^1].Color);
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
	[InlineData('y', "power device=alpha cycle")]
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

		foreach (var key in "ofycwdbxra")
			Assert.Equal(ConsoleAction.None, keys.Dispatch(Char(key)));

		Assert.Equal(10, model.Log.Count);
		Assert.Equal(ConsoleActionKind.Refresh, keys.Dispatch(Char('s')).Kind);
	}

	[Fact]
	public void Keys_CloneAsksForTheSelectedDevice()
	{
		var action = new KeyDispatcher(CreateModel()).Dispatch(Char('c'));

		Assert.Equal(new ConsoleAction(ConsoleActionKind.Clone, "alpha"), action);
	}

	[Theory]
	[InlineData("", "alpha-1")]
	[InlineData("alpha-1", "alpha-2")]
	[InlineData("alpha-1 alpha-2", "alpha-3")]
	public void CloneNaming_PicksTheFirstUnusedSuffix(string existing, string expected)
	{
		var sent = new List<string>();
		var taken = existing.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();

		CloneNaming.Clone("alpha", taken, line =>
		{
			sent.Add(line);
			return "OK";
		});

		Assert.Equal($"clone device=alpha name={expected}", Assert.Single(sent));
	}

	[Fact]
	public void CloneNaming_RetriesPastANameTakenMidClone()
	{
		var sent = new List<string>();

		var reply = CloneNaming.Clone("alpha", new HashSet<string>(), line =>
		{
			sent.Add(line);
			return sent.Count == 1 ? "ERR already-registered Device name alpha-1 is already registered." : "OK";
		});

		Assert.Equal("OK", reply);
		Assert.Equal(new[] { "clone device=alpha name=alpha-1", "clone device=alpha name=alpha-2" }, sent);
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
	public void Keys_HelpIsGlobal()
	{
		var keys = new KeyDispatcher(new ConsoleModel("localhost", 4100));

		Assert.Equal(new ConsoleAction(ConsoleActionKind.Send, "help"), keys.Dispatch(Char('?')));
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
			var server = sockets.RunAsync("scripted lab server", async token =>
			{
				var connection = await sockets.AcceptAsync(listener);
				sockets.Log($"[Test] Peer connected on {listener.LocalEndpoint}.");
				var stream = connection.GetStream();
				await stream.WriteAsync("* lab ready instance=test\n"u8.ToArray(), token);
				await sockets.ReadLineAsync(new StreamReader(stream));
				await stream.WriteAsync("OK status\n* device=alpha activity=cleared\n"u8.ToArray(), token);
				return connection;
			});

			var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
			using var client = await sockets.RunBlockingAsync("lab client connect", listener, () => new LabClient("127.0.0.1", port));
			var order = new System.Collections.Concurrent.ConcurrentQueue<string>();
			var raised = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

			client.LineReceived += line =>
			{
				order.Enqueue(line);
				raised.TrySetResult();
			};

			await sockets.RunBlockingAsync("status command", client, () => client.Execute("status", reply =>
			{
				// Give a wrongly ordered event every chance to overtake.
				Thread.Sleep(50);
				order.Enqueue(reply[^1]);
			}));

			await sockets.RunAsync("event after reply", token => raised.Task.WaitAsync(token));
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
			sockets.RunAsync($"console update on port {port}", token =>
			{
				while (!done())
				{
					if (token.IsCancellationRequested)
						sockets.Log(string.Join("\n", model.Log.Select(entry => entry.Text)));

					token.ThrowIfCancellationRequested();

					while (updates.TryDequeue(out var update))
						update();

					model.EnsureSelection();
					Thread.Sleep(10);
				}

				return Task.CompletedTask;
			}).GetAwaiter().GetResult();
		}

		try
		{
			sockets.Log($"[Test] Lab host listening on port {port}.");
			using var other = sockets.Run("lab client connect", host, () => new LabClient("127.0.0.1", port));

			sockets.Run("device registration", other, () => other.Register("alpha", new Dictionary<string, string> { ["mac"] = "02:00:00:00:00:01" }));

			using var session = new ConsoleSession(model, keys, updates.Enqueue);

			Assert.True(sockets.Run("console connect", host, () => session.TryConnect()));
			session.Start();
			Pump(() => model.Connected && model.Find("alpha") != null);
			session.Select(model.SelectedName);
			session.Send("status", model.SelectedName);
			Pump(() => model.Log.Any(entry => entry.Text == "OK status"));
			Assert.Equal(ScreenColor.Green, model.Log.Single(entry => entry.Text == "OK status").Color);

			sockets.Run("deselect", other, () => other.Select(null));
			session.Send("select none", model.SelectedName);
			Pump(() => model.Log.Any(entry => entry.Text == "OK selected=none"));

			sockets.Run("set activity", other, () => other.SetActivity("alpha", "Testing", "from elsewhere"));
			Pump(() => model.Find("alpha").ActivityDescription == "from elsewhere");

			sockets.Run("clear activity", other, () => other.ClearActivity("alpha"));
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
