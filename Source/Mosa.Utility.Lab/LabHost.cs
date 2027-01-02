// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

// The engine root. Owns the startup sequence (spec 4.1: reconcile,
// bind, emit PXE statics, auto-run script, ready), the session
// registry, and total teardown (4.2). One instance per process;
// the (home, port) pair is the lab instance.
public sealed class LabHost : IDisposable
{
	private readonly LabOptions options;
	private readonly TaskCompletionSource completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly List<Session> sessions = new List<Session>();
	private readonly CommandDispatcher dispatcher;
	private readonly HashSet<Task> deviceActions = new();
	private readonly object instanceRecordSync = new object();
	private readonly object powerExitSync = new object();
	private System.Threading.Timer childMonitor;
	private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> switchPowerStates = new System.Collections.Concurrent.ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	internal TimeProvider PowerClock { get; set; } = TimeProvider.System;

	private LabHome home;
	private LabLog log;
	private InstanceRecord record;
	private DeviceRegistry registry;

	private System.Net.Sockets.TcpListener listener;
	private int nextSessionId;
	private int runSequence;
	private int qemuSequence;
	private int shutdownRequested;

	private bool disposed;
	private bool ownsInstanceRecord;

	internal int ShutdownTimeoutSeconds { get; set; } = 30;

	public static string ToolVersion => typeof(LabHost).Assembly.GetName().Version?.ToString() ?? "0.0.0";

	private LabHost(LabOptions options)
	{
		this.options = options;
		dispatcher = new CommandDispatcher(this);
	}

	public int BoundPort { get; private set; }

	public event Action<int, string> ConnectionAccepted;

	// The lab's LAN address, carried in limine.conf for the OS
	// connect-back (spec 14.1): the first non-loopback IPv4 of this
	// host, or loopback when there is none.
	public string LabIp { get; private set; }

	private static string DetectLabIp()
	{
		foreach (var address in System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName()))
		{
			if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(address))
				return address.ToString();
		}

		return "127.0.0.1";
	}

	internal Task DispatchAsync(Session session, string line) => dispatcher.ExecuteAsync(session, line);

	internal void ReleaseSession(Session session)
	{
		lock (registry.SyncRoot)
		{
			foreach (var device in registry.Devices)
			{
				var shutDown = !disposed && device.OnDisconnectPolicy == "shutdown" && device.LeaseHolder == session;
				device.ReleaseLease(session);

				if (shutDown)
				{
					ClearPowerOff(device);
					ScheduleDeviceAction(device, "session", "on-disconnect shutdown", () => ShutDownDeviceAsync(device, true));
				}
			}
		}

		session.Selected = null;

		lock (sessions)
			sessions.Remove(session);

		foreach (var device in registry.Devices)
		{
			if (device.TakeActivity(session) != null)
				SendActivityEvent(device, null, "activity=cleared");
		}
	}

	internal void SetActivity(Device device, DeviceActivity activity)
	{
		device.SetActivity(activity);

		var description = activity.Description == null ? "" : $" description={DeviceActivity.QuoteText(activity.Description)}";
		SendActivityEvent(device, activity.Owner, $"activity status={activity.Status}{description}");
	}

	internal void ClearActivity(Device device)
	{
		if (device.TakeActivity() is { } cleared)
			SendActivityEvent(device, cleared.Owner, "activity=cleared");
	}

	// The one lab-wide event: a nudge to every session that the device set changed.
	internal void SendDeviceChanged(string name, string change)
	{
		var line = $"* device={name} device-changed change={change}";

		lock (sessions)
		{
			foreach (var session in sessions)
			{
				try
				{
					session.SendLine(line);
				}
				catch (Exception exception) when (exception is IOException or ObjectDisposedException)
				{
					log.Write("session", $"session {session.Id}: could not send device-changed event: {exception.Message}");
				}
			}
		}
	}

	// To the session that set the activity, and to followers.
	private void SendActivityEvent(Device device, Session owner, string eventText)
	{
		var line = $"* device={device.Name} {eventText}";

		lock (sessions)
		{
			foreach (var session in sessions)
			{
				if (session != owner && !session.IsFollowing(device))
					continue;

				try
				{
					session.SendLine(line);
				}
				catch (Exception exception) when (exception is IOException or ObjectDisposedException)
				{
					log.Write("session", $"session {session.Id}: could not send activity event: {exception.Message}");
				}
			}
		}
	}

	internal void ArmProfilePowerOff(Device device) => SetPowerOff(device, device.Config is { } config ? config.PowerOffAfter : 600);

	internal void SetPowerOff(Device device, double? seconds)
	{
		lock (registry.SyncRoot)
			lock (device.LeaseLock)
			{
				if (disposed || Completion.IsCompleted)
					throw new LabException("shutting-down", "The lab is shutting down.");

				ClearPowerOff(device);

				if (seconds == null)
					return;

				device.PowerClock = PowerClock;
				device.PowerOffDeadline = PowerClock.GetUtcNow().AddSeconds(seconds.Value);
				var version = device.PowerOffVersion;
				var delay = TimeSpan.FromSeconds(Math.Min(seconds.Value, 86400));
				device.PowerOffTimer = PowerClock.CreateTimer(_ => PowerOffExpired(device, version), null, delay, Timeout.InfiniteTimeSpan);
			}
	}

	internal void ClearPowerOff(Device device)
	{
		lock (registry.SyncRoot)
			lock (device.LeaseLock)
			{
				device.PowerOffVersion++;
				device.PowerOffDeadline = null;
				device.PowerOffTimer?.Dispose();
				device.PowerOffTimer = null;
			}
	}

	private void PowerOffExpired(Device device, long version)
	{
		lock (registry.SyncRoot)
			lock (device.LeaseLock)
			{
				if (disposed || Completion.IsCompleted || device.Unregistered || version != device.PowerOffVersion
					|| device.PowerOffDeadline is not { } deadline)
					return;

				var remaining = deadline - device.PowerClock.GetUtcNow();

				if (remaining > TimeSpan.Zero)
				{
					device.PowerOffTimer.Change(remaining > TimeSpan.FromDays(1) ? TimeSpan.FromDays(1) : remaining, Timeout.InfiniteTimeSpan);
					return;
				}

				ClearPowerOff(device);
				ScheduleDeviceAction(device, "power", "timed power-off", () => PowerOffAndAbortAsync(device));
			}
	}

	private void ScheduleDeviceAction(Device device, string scope, string description, Func<Task> action)
	{
		lock (registry.SyncRoot)
		{
			if (disposed || Completion.IsCompleted || device.Unregistered)
				return;

			var previous = device.PowerAction;
			var task = Task.Run(async () =>
			{
				try
				{
					if (!previous.IsCompleted)
						await previous;

					await action();
					log.Write(scope, $"device {device.Name}: {description} completed.");
				}
				catch (LabException exception) when (exception.Code == "power-busy")
				{
					log.Write(scope, $"device {device.Name}: {description} skipped: {exception.Message}");
				}
				catch (Exception exception)
				{
					log.Write(scope, $"device {device.Name}: {description} failed: {exception}");
					throw;
				}
			});

			device.PowerAction = task;
			deviceActions.Add(task);
			_ = task.ContinueWith(completed =>
			{
				lock (registry.SyncRoot)
				{
					if (!completed.IsFaulted)
						deviceActions.Remove(completed);
					else
						_ = completed.Exception;
				}
			}, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
		}
	}

	internal async Task WaitForDeviceActionsAsync()
	{
		while (true)
		{
			Task[] pending;

			lock (registry.SyncRoot)
				pending = deviceActions.ToArray();

			if (pending.Length == 0)
				return;

			await Task.WhenAll(pending);

			lock (registry.SyncRoot)
				deviceActions.RemoveWhere(task => task.IsCompletedSuccessfully);
		}
	}

	internal async Task PowerOffDeviceAsync(Device device)
	{
		ClearPowerOff(device);

		if (device.Config?.Kind == "physical")
		{
			PowerDriver.Off(this, device);
		}
		else if (device.Config?.Kind == "virtual-qemu")
		{
			BeginPowerTransition(device, "stopping", "qemu");

			try
			{
				if (device.Qemu?.IsRunning == true)
					await device.Qemu.StopAsync(false);

				CompletePowerTransition(device, "off", "qemu");
			}
			catch (Exception exception) when (exception is IOException or InvalidOperationException or ObjectDisposedException or System.ComponentModel.Win32Exception)
			{
				CompletePowerTransition(device, "off", "qemu", "internal");
				throw new LabException("internal", $"Could not confirm power-off for device {device.Name}: {exception.Message}");
			}
		}
		else
		{
			throw new LabException("unsupported", $"Device {device.Name} cannot be powered off by this device kind.");
		}
	}

	private async Task PowerOffAndAbortAsync(Device device)
	{
		var run = device.ActiveRun;

		if (run != null)
		{
			run.PowerOffManaged = true;
			run.Aborted = true;
		}

		try
		{
			await PowerOffDeviceAsync(device);
		}
		finally
		{
			if (run != null)
				await FinishRunAsync(run, run.ExitCode ?? -1);
		}
	}

	public void SaveConfig() => home.SaveLabConfig(Config);

	internal void ForgetDevice(Device device)
	{
		ClearPowerOff(device);
		ClearActivity(device);
		lock (device.SerialSourceLock)
		{
			device.SerialSource?.Dispose();
			device.SerialSource = null;
		}

		device.Qemu?.Dispose();
		device.Qemu = null;

		lock (sessions)
		{
			foreach (var session in sessions)
			{
				if (session.Selected == device)
					session.Selected = null;

				session.SetFollowing(device, false);
			}
		}
	}

	// Run ids are the instance's plain sequence (spec 10.5 shows
	// run=12); the token's sequel is the same number in base 36,
	// zero-padded to three (protocol 1.4).
	internal int NextRunSequence() => System.Threading.Interlocked.Increment(ref runSequence);

	internal int NextQemuSequence() => System.Threading.Interlocked.Increment(ref qemuSequence);

	internal string TokenFor(int sequence)
	{
		const string digits = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";
		var sequel = "";

		for (var n = sequence; n > 0; n /= 36)
			sequel = digits[n % 36] + sequel;

		return $"{InstanceId}-{sequel.PadLeft(3, '0')}";
	}

	// Starts a run whose staging already completed (the dispatcher
	// stages with the run's token). The record exists on disk, in
	// the RUNNING state, before the device is powered (spec 10.2).
	public Run BeginRun(Session owner, Device device, string runId, string token, int timeoutSeconds, SerialLogValidation checks, string checksName, DeviceImage image, bool checksAllContains = false)
	{
		if (device.Config?.Kind == "physical")
			return BeginPhysicalRun(owner, device, runId, token, timeoutSeconds, checks, checksName, image, checksAllContains);

		var folder = Path.Combine(device.Folder, "runs", $"{DateTimeOffset.Now:yyyyMMdd-HHmmss}-{runId}");
		Directory.CreateDirectory(folder);

		var run = new Run
		{
			Id = runId,
			Device = device,
			Owner = owner,
			Token = token,
			Folder = folder,
			Started = DateTimeOffset.Now,
			Image = image,
			TimeoutSeconds = timeoutSeconds,
			Checks = checks,
			ChecksName = checksName,
		};

		device.ActiveRun = run;
		WriteRunRecord(run, null);
		SendRunEvent(run, $"stage=capturing");
		run.Stage = "capturing";

		var serialLog = Path.Combine(folder, "serial.log");
		var qemu = new QemuDevice(device);
		device.Qemu = qemu;
		qemu.SerialReceived += chunk => RouteSerial(run, chunk);
		qemu.Exited += code =>
		{
			ReconcileQemuPower(device);
			_ = FinishRunAsync(run, code);
		};

		BeginPowerTransition(device, "starting", "qemu");

		try
		{
			qemu.Start(this, device.LastInstance.ArtifactPath, serialLog);
			CompletePowerTransition(device, "on", "qemu");
			ArmProfilePowerOff(device);
		}
		catch (LabException exception)
		{
			CompletePowerTransition(device, "off", "qemu", exception.Code);

			// No child exists, so no exit will ever finish this
			// run: close its record as an ERROR here, or it would
			// sit in RUNNING forever and hold the device.
			run.Finished = true;
			run.Stage = "powered";
			WriteRunRecord(run, "ERROR");
			device.ActiveRun = null;
			throw;
		}

		RegisterChild(device, qemu);

		run.Stage = "powered";
		SendRunEvent(run, $"stage=powered");
		run.Stage = "booting";
		SendRunEvent(run, $"stage=booting");

		_ = RunTimeoutAsync(run);
		return run;
	}

	// A physical run: capture first, then the device is treated
	// as powered (actually powering it is the power driver's
	// step, wired into this same spot), and PXE takes it from
	// there. There is no child to exit, so the run ends by
	// timeout, abort, guest shutdown, or an early pass.
	private Run BeginPhysicalRun(Session owner, Device device, string runId, string token, int timeoutSeconds, SerialLogValidation checks, string checksName, DeviceImage image, bool checksAllContains)
	{
		var folder = Path.Combine(device.Folder, "runs", $"{DateTimeOffset.Now:yyyyMMdd-HHmmss}-{runId}");
		Directory.CreateDirectory(folder);

		var run = new Run
		{
			Id = runId,
			Device = device,
			Owner = owner,
			Token = token,
			Folder = folder,
			Started = DateTimeOffset.Now,
			Image = image,
			TimeoutSeconds = timeoutSeconds,
			Checks = checks,
			ChecksName = checksName,
			Physical = true,
			ChecksAllContains = checksAllContains,
		};

		device.ActiveRun = run;
		WriteRunRecord(run, null);
		run.Stage = "capturing";
		SendRunEvent(run, "stage=capturing");

		try
		{
			if (device.Config.Serial != null)
				EnsureSerialSource(device);
			else if (checks != null)
				throw new LabException("no-serial", $"Device {device.Name} has no serial channel to check against.");
		}
		catch (LabException)
		{
			run.Finished = true;
			run.Stage = "capturing";
			WriteRunRecord(run, "ERROR");
			device.ActiveRun = null;
			throw;
		}

		run.SerialLogStream = new FileStream(Path.Combine(folder, "serial.log"), FileMode.Create, FileAccess.Write, FileShare.Read);
		Talkback.Register(run);

		// Power, when the device declares a method: capture is
		// armed and the token registered, so nothing the device
		// does from its first instruction is missed. A device
		// with no power method is assumed already on. A
		// configured method that fails closes the run as an
		// ERROR at the powered stage, like a QEMU launch failure.
		if (!string.IsNullOrEmpty(device.Config.Power))
		{
			run.Stage = "powered";

			try
			{
				PowerDriver.On(this, device);
			}
			catch (LabException)
			{
				run.Finished = true;
				WriteRunRecord(run, "ERROR");
				device.ActiveRun = null;
				Talkback.Unregister(run);
				throw;
			}
		}
		else
		{
			ArmProfilePowerOff(device);
		}

		run.Stage = "powered";
		SendRunEvent(run, "stage=powered");
		run.Stage = "booting";
		SendRunEvent(run, "stage=booting");
		_ = RunTimeoutAsync(run);
		return run;
	}

	// The device's serial channel, created on first need and
	// kept for the lab's lifetime (spec 12.1). Its bytes route
	// by whether a run is active: filed and checked during a
	// run, live-streamed to followers only otherwise (capture
	// is filed only during runs - the rolling-log rule).
	internal ISerialSource EnsureSerialSource(Device device)
	{
		lock (device.SerialSourceLock)
			return EnsureSerialSourceCore(device);
	}

	private ISerialSource EnsureSerialSourceCore(Device device)
	{
		if (device.SerialSource != null)
			return device.SerialSource;

		var config = device.Config ?? throw new LabException("no-serial", $"Device {device.Name} has no configuration.");
		var serial = config.Serial ?? throw new LabException("no-serial", $"Device {device.Name} has no serial channel configured.");

		ISerialSource source;

		if (serial == "udp")
			source = new UdpSerialSource(this, device);
		else if (serial.StartsWith("tcp:"))
		{
			var parts = serial[4..].Split(':');

			if (parts.Length != 2 || !int.TryParse(parts[1], out var port))
				throw new LabException("bad-config", $"serial \"{serial}\" is not tcp:<host>:<port>.");

			source = new TcpSerialSource(parts[0], port);
		}
		else
			source = new PortSerialSource(serial);

		source.Received += chunk => OnDeviceSerial(device, chunk);
		device.SerialSource = source;

		try
		{
			source.Start();
		}
		catch (Exception exception)
		{
			device.SerialSource = null;
			source.Dispose();
			throw new LabException("no-serial", $"Could not open serial \"{serial}\" for device {device.Name}: {exception.Message}");
		}

		return source;
	}

	private void OnDeviceSerial(Device device, byte[] chunk)
	{
		if (device.ActiveRun is { Physical: true } run && !run.Finished)
		{
			RouteSerial(run, chunk);
			return;
		}

		// No run: watchers only, nothing filed.
		lock (sessions)
		{
			foreach (var session in sessions)
			{
				if (!session.IsFollowing(device))
					continue;

				var mode = session.SerialModeFor(device);

				if (mode == "hex")
					session.SendData("serial", device.Name, null, "hex", System.Text.Encoding.ASCII.GetBytes(Convert.ToHexString(chunk)));
				else if (mode == "text")
					session.SendData("serial", device.Name, null, "text", EscapeText(chunk));
			}
		}
	}

	private async Task RunTimeoutAsync(Run run)
	{
		await Task.Delay(TimeSpan.FromSeconds(run.TimeoutSeconds));

		if (run.Finished || disposed)
			return;

		run.TimedOut = true;

		if (run.Device.Qemu != null)
			await run.Device.Qemu.StopAsync(true);
		else if (run.Physical)
			_ = FinishRunAsync(run, -1);
	}

	public void AbortRun(Run run)
	{
		run.Aborted = true;

		if (run.Device.Qemu != null)
			_ = run.Device.Qemu.StopAsync(false);
		else if (run.Physical)
			_ = FinishRunAsync(run, -1);
	}

	// Finishes a run exactly once, on whatever exit path arrived
	// first (child exit, with timeout/abort flags already set by
	// their watchers). Power-down is attempted on every path.
	private Task FinishRunAsync(Run run, int exitCode)
	{
		lock (run)
		{
			if (run.FinishTask != null)
				return run.FinishTask;

			if (run.Finished)
				return Task.CompletedTask;

			var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			run.FinishTask = completion.Task;
			_ = CompleteRunAsync();
			return run.FinishTask;

			async Task CompleteRunAsync()
			{
				try
				{
					await FinishRunCoreAsync(run, exitCode);
					completion.SetResult();
				}
				catch (Exception exception)
				{
					try
					{
						log?.Write("run", $"device {run.Device.Name} run {run.Id}: finalization failed: {exception}");
					}
					catch (Exception loggingFailure)
					{
						exception = new IOException($"Run {run.Id} finalization and failure logging failed.", new AggregateException(exception, loggingFailure));
					}

					completion.SetException(exception);
					// Observe faults for fire-and-forget callers; awaiting teardown still receives them.
					_ = completion.Task.Exception;
				}
			}
		}
	}

	private async Task FinishRunCoreAsync(Run run, int exitCode)
	{
		run.Finished = true;
		run.ExitCode = exitCode;

		var device = run.Device;
		var finalizationFailures = new List<Exception>();

		if (run.Physical)
		{
			Attempt(() => run.SerialLogStream?.Dispose());
			run.SerialLogStream = null;
			Attempt(() => Talkback.Unregister(run));

			// Power-down is attempted on every exit path - for
			// a plug the lab can switch, and never for a shared
			// plug, which may be feeding another device.
			if (!disposed && !run.PowerOffManaged && PowerDriver.HasSwitch(device))
			{
				try
				{
					if (!PowerDriver.IsShared(this, device))
						PowerDriver.Off(this, device);
				}
				catch (LabException exception)
				{
					log.Write("power", $"device {device.Name}: power-off at run end failed: {exception.Message}");
				}
			}
		}

		if (device.Qemu != null && device.Qemu.IsRunning)
		{
			try
			{
				await device.Qemu.StopAsync(true);
			}
			catch (Exception exception) when (disposed)
			{
				finalizationFailures.Add(exception);
			}
		}

		run.Stage = "validating";
		SendRunEvent(run, $"stage=validating");

		if (!run.Physical)
			SendRunEvent(run, $"child-exited code={exitCode}");

		string result;
		string detail = null;
		IReadOnlyList<string> failures = Array.Empty<string>();
		var serialLog = Path.Combine(run.Folder, "serial.log");
		var serialText = !run.Aborted && File.Exists(serialLog) ? File.ReadAllText(serialLog) : "";

		// Verdict precedence: the run's own endings outrank the
		// guest-shutdown flag. The flag is a claim that the guest
		// complied; an abort or the run's own timeout is a fact
		// about the run, and a guest that ignored the request
		// until its timeout must report TIMEOUT, not guest-shutdown.
		if (run.Aborted)
		{
			result = "ABORTED";
		}
		else if (run.TimedOut)
		{
			result = "TIMEOUT";
			detail = $"no completion within {run.TimeoutSeconds}s";
		}
		else if (run.GuestShutdown)
		{
			result = "ERROR";
			detail = "guest-shutdown";
		}
		else if (run.EarlyPass)
		{
			result = "PASS";
		}
		else if (run.Checks != null)
		{
			failures = run.Checks.Evaluate(serialText);
			result = failures.Count == 0 ? "PASS" : "FAIL";

			if (failures.Count > 0)
				detail = failures[0];
		}
		else
		{
			result = exitCode == 0 ? "PASS" : "FAIL";

			if (exitCode != 0)
				detail = $"child-exited code={exitCode}";
		}

		Attempt(() => WriteRunRecord(run, result));
		Attempt(() => WriteResultFile(run, result, failures));

		var duration = (DateTimeOffset.Now - run.Started).TotalSeconds;

		if (result == "PASS")
		{
			SendRunLine(run.Owner, $"OK device={device.Name} run={run.Id} result=PASS duration={duration:F1} serial-bytes={run.SerialBytes}");
		}
		else if (result == "ERROR" && run.GuestShutdown)
		{
			SendRunLine(run.Owner, $"ERR run-failed device={device.Name} run={run.Id} result=ERROR stage={run.Stage} detail=\"guest-shutdown\"");
		}
		else
		{
			var line = $"ERR run-failed device={device.Name} run={run.Id} result={result} stage={run.Stage}";

			if (detail != null)
				line += $" detail={Channel.Quote(detail)}";

			SendRunLine(run.Owner, line);
		}

		Log.Write("run", $"device {device.Name} run {run.Id} finished: {result} (exit {exitCode}, {run.SerialBytes} serial bytes).");

		if (device.Qemu?.IsRunning != true)
			Attempt(() => UnregisterChild(device));

		Attempt(() => registry.PruneAllRuns(Config.KeepRuns, false));
		device.CompleteRunLease(run);
		device.ActiveRun = null;

		if (finalizationFailures.Count != 0)
			throw new IOException($"Run {run.Id} finalization incomplete: {string.Join("; ", finalizationFailures.Select(failure => failure.Message))}");

		void Attempt(Action action)
		{
			try
			{
				action();
			}
			catch (Exception exception) when (disposed)
			{
				finalizationFailures.Add(exception);
			}
		}
	}

	private void WriteRunRecord(Run run, string result)
	{
		var device = run.Device;
		var builder = new System.Text.StringBuilder();

		builder.AppendLine($"run={run.Id}");
		builder.AppendLine($"device={device.Name}");
		builder.AppendLine($"mac={device.Mac}");
		builder.AppendLine($"kind={device.Config?.Kind}");
		builder.AppendLine($"image={run.Image.Identity}");
		builder.AppendLine($"build={run.Image.Manifest.Build}");
		builder.AppendLine($"token={run.Token}");
		builder.AppendLine($"started={run.Started:O}");

		if (result == null)
		{
			builder.AppendLine("state=RUNNING");
		}
		else
		{
			var finished = DateTimeOffset.Now;
			builder.AppendLine($"finished={finished:O}");
			builder.AppendLine($"result={result}");
			builder.AppendLine($"stage-reached={run.Stage}");
			builder.AppendLine($"duration={(finished - run.Started).TotalSeconds:F1}");
			builder.AppendLine($"serial-bytes={run.SerialBytes}");

			if (run.ChecksName != null)
				builder.AppendLine($"checks={run.ChecksName}");

			if (run.ExitCode != null)
				builder.AppendLine($"exit-code={run.ExitCode}");
		}

		File.WriteAllText(Path.Combine(run.Folder, "run.txt"), builder.ToString());
	}

	private static void WriteResultFile(Run run, string result, IReadOnlyList<string> failures)
	{
		var builder = new System.Text.StringBuilder();
		builder.AppendLine($"Validation Result: {(result == "PASS" ? "PASSED" : result)}");

		foreach (var failure in failures)
			builder.AppendLine(failure);

		File.WriteAllText(Path.Combine(run.Folder, "result.txt"), builder.ToString());
	}

	// Run events go to the run's owner; device events also reach
	// followers (protocol 7). Unowned events live in the lab log.
	private void SendRunLine(Session owner, string line)
	{
		try
		{
			owner.SendLine(line);
		}
		catch (Exception exception) when (disposed && exception is IOException or ObjectDisposedException)
		{
			log?.Write("teardown", $"run owner disconnected before notification: {exception.Message}");
		}
	}

	internal void SendRunEvent(Run run, string eventText)
	{
		var line = $"* device={run.Device.Name} run={run.Id} {eventText}";
		SendRunLine(run.Owner, line);

		lock (sessions)
		{
			foreach (var session in sessions)
			{
				if (session != run.Owner && session.IsFollowing(run.Device))
					SendRunLine(session, line);
			}
		}
	}

	internal void SendDeviceEvent(Device device, string eventText, Session except = null)
	{
		var line = $"* device={device.Name} {eventText}";

		lock (sessions)
		{
			foreach (var session in sessions)
			{
				if (session != except && (session == device.LeaseHolder || session.IsFollowing(device)))
					session.SendLine(line);
			}
		}
	}

	// A powered QEMU device whose process is gone is off, however it ended.
	private void ReconcileQemuPower(Device device)
	{
		lock (powerExitSync)
		{
			if (device.Qemu == null || device.Qemu.IsRunning || device.PowerStage != "on")
				return;

			ClearPowerOff(device);
			CompletePowerTransition(device, "off", "qemu");
		}
	}

	// Periodic safety net: the process is asked directly, so a missed exit notification cannot leave a device on.
	internal void CheckQemuChildren()
	{
		if (disposed)
			return;

		foreach (var device in registry.Devices.ToArray())
		{
			try
			{
				var qemu = device.Qemu;

				if (qemu == null)
					continue;

				ReconcileQemuPower(device);
				qemu.ReportExit();
			}
			catch (Exception exception) when (exception is IOException or InvalidOperationException or ObjectDisposedException or System.ComponentModel.Win32Exception)
			{
				log.Write("qemu", $"device {device.Name}: child check failed: {exception.Message}");
			}
		}
	}

	internal void BeginPowerTransition(Device device, string stage, string method)
	{
		var current = device.PowerState;
		var since = stage == "starting" ? PowerClock.GetUtcNow() : current.Since;
		device.SetPowerState(stage, since);
		SendPowerEvent(device, $"power={stage} method={method}");
	}

	internal void CompletePowerTransition(Device device, string stage, string method, string error = null)
	{
		var since = stage == "off" ? null : device.PowerState.Since;
		device.SetPowerState(stage, since);

		if (stage is "on" or "off")
			device.LastPowerAction = stage;

		var errorField = error == null ? "" : $" error={error}";
		SendPowerEvent(device, $"power={stage} method={method}{errorField}");
	}

	private void SendPowerEvent(Device device, string eventText)
	{
		if (device.ActiveRun is { } run)
			SendRunEvent(run, eventText);
		else
			SendDeviceEvent(device, eventText);
	}

	// Serial bytes from a device: counted for the run, then
	// streamed to the owner and followers per each client's mode
	// for the device. hex/text cross only as labeled data blocks
	// (protocol 5.9); milestones sends nothing raw.
	private void RouteSerial(Run run, byte[] chunk)
	{
		run.SerialBytes += chunk.Length;

		if (run.Physical)
		{
			run.SerialLogStream?.Write(chunk, 0, chunk.Length);
			run.SerialLogStream?.Flush();

			if (run.SerialBuffer.Length < 4 * 1024 * 1024)
				run.SerialBuffer.Write(chunk, 0, chunk.Length);

			// Early pass: with only contains checks, a clean
			// evaluation can never turn into a failure later.
			if (run.Checks != null && run.ChecksAllContains && !run.Finished)
			{
				var text = System.Text.Encoding.UTF8.GetString(run.SerialBuffer.ToArray());

				if (run.Checks.Evaluate(text).Count == 0)
				{
					run.EarlyPass = true;
					_ = FinishRunAsync(run, -1);
					return;
				}
			}
		}

		RouteSerialTo(run.Owner, run, chunk);

		lock (sessions)
		{
			foreach (var session in sessions)
			{
				if (session != run.Owner && session.IsFollowing(run.Device))
					RouteSerialTo(session, run, chunk);
			}
		}
	}

	private static void RouteSerialTo(Session session, Run run, byte[] chunk)
	{
		switch (session.SerialModeFor(run.Device))
		{
			case "hex":
				session.SendData("serial", run.Device.Name, run.Id, "hex", System.Text.Encoding.ASCII.GetBytes(Convert.ToHexString(chunk)));
				break;

			case "text":
				session.SendData("serial", run.Device.Name, run.Id, "text", EscapeText(chunk));
				break;
		}
	}

	private static byte[] EscapeText(byte[] chunk)
	{
		var builder = new System.Text.StringBuilder();

		foreach (var b in chunk)
		{
			if (b is >= 0x20 and < 0x7F || b is (byte)'\n' or (byte)'\r' or (byte)'\t')
				builder.Append((char)b);
			else
				builder.Append($"\\x{b:X2}");
		}

		return System.Text.Encoding.ASCII.GetBytes(builder.ToString());
	}

	private void RegisterChild(Device device, QemuDevice qemu)
	{
		lock (instanceRecordSync)
		{
			if (!ownsInstanceRecord)
				throw new LabException("shutting-down", "The lab no longer owns its instance record.");

			record.Children.RemoveAll(child => child.Device == device.Name);
			record.Children.Add(new InstanceRecord.ChildEntry(device.Name, qemu.Pid, qemu.Started, qemu.Qmp.EndpointDescription, Path.Combine(device.InstanceFolder, "qemu.pid")));
			home.SaveInstanceRecord(record);
		}
	}

	private void UnregisterChild(Device device)
	{
		lock (instanceRecordSync)
		{
			if (ownsInstanceRecord && record.Children.RemoveAll(child => child.Device == device.Name) > 0)
				home.SaveInstanceRecord(record);
		}
	}

	// A manually powered QEMU child (power on, outside a run)
	// starts here so its exit is reported, never repaired (7).
	public QemuDevice StartQemuManually(Device device, string serialLogPath)
	{
		var qemu = new QemuDevice(device);
		device.Qemu = qemu;
		qemu.SerialReceived += chunk => OnDeviceSerial(device, chunk);
		qemu.Exited += code =>
		{
			ReconcileQemuPower(device);

			if (device.ActiveRun == null)
			{
				Log.Write("qemu", $"device {device.Name}: child exited code={code} (manual power).");
				SendDeviceEvent(device, $"child-exited code={code}");
				UnregisterChild(device);
			}
		};

		BeginPowerTransition(device, "starting", "qemu");

		try
		{
			qemu.Start(this, device.LastInstance.ArtifactPath, serialLogPath);
		}
		catch (LabException exception)
		{
			CompletePowerTransition(device, "off", "qemu", exception.Code);
			throw;
		}

		CompletePowerTransition(device, "on", "qemu");
		ArmProfilePowerOff(device);
		RegisterChild(device, qemu);
		return qemu;
	}

	public Run FindActiveRun(string runId)
	{
		foreach (var device in registry.Devices)
		{
			if (device.ActiveRun != null && device.ActiveRun.Id == runId)
				return device.ActiveRun;
		}

		return null;
	}

	public static LabHost Start(LabOptions options, Action<LabHost> onListening = null)
		=> Start(options, onListening, null);

	internal static LabHost Start(LabOptions options, Action<LabHost> onListening, Action<int> beforeTcpBind)
	{
		ArgumentNullException.ThrowIfNull(options);

		var host = new LabHost(options);

		try
		{
			host.Startup(beforeTcpBind);
			onListening?.Invoke(host);
			host.RunStartupScripts();

			if (!host.disposed && !host.Completion.IsCompleted)
			{
				host.log.Write("lab", $"instance {host.InstanceId} started on port {host.BoundPort}, home {options.Home}: {host.registry.Devices.Count} device(s), keep-runs {host.Config.KeepRuns}.");
				_ = host.AcceptLoop();
			}

			return host;
		}
		catch
		{
			host.Dispose();
			throw;
		}
	}

	// The exit code a startup script earned (ScriptRunner's
	// 0/1/2), when one ran; Program returns it as the process
	// exit code - the batch contract (spec 22).
	public int? ScriptExitCode { get; private set; }

	// Startup scripts, in order: the handed script (the CI
	// bootstrap), then the home's own lab.script. A handed
	// script that fails hard (2) in an automated lab shuts the
	// lab down again - a batch job should fail, not hang. The
	// home's lab.script only ever logs its failures: a bad edit
	// in a persistent home must not brick the lab, the same rule
	// device.txt lives by.
	private void RunStartupScripts()
	{
		if (options.NoAutorun)
			return;

		if (options.ScriptPath != null)
		{
			ScriptExitCode = ScriptRunner.Run(this, options.ScriptPath, options.ScriptVariables);

			if (ScriptExitCode == 2 && options.Automated)
				RequestShutdown("startup script failed");
		}

		WaitForRequestedShutdown();

		if (disposed || Completion.IsCompleted)
			return;

		var homeScript = Path.Combine(options.Home, "lab.script");

		if (File.Exists(homeScript))
			ScriptRunner.Run(this, homeScript);

		WaitForRequestedShutdown();
	}

	private void WaitForRequestedShutdown()
	{
		if (System.Threading.Volatile.Read(ref shutdownRequested) != 0)
			Completion.GetAwaiter().GetResult();
	}

	public LabOptions Options => options;

	public PxeService Pxe { get; private set; }

	internal TalkbackListener Talkback { get; private set; }

	// A guest is connected back when its device has an active
	// run whose token a guest stream has claimed (protocol
	// 5.6's delivery channel for guest requests).
	public bool GuestBound(Device device)
		=> device.ActiveRun != null && Talkback != null && Talkback.IsBound(device.ActiveRun);

	// Guest requests (protocol 5.6) travel on the connect-back
	// stream as a single line; acting on them is the OS's part.
	public bool SendGuestRequest(Device device, string word)
	{
		var run = device.ActiveRun;

		if (run != null && word == "shutdown")
		{
			run.GuestShutdownAcknowledged = false;
			run.ShutdownReply = "";
			run.ShutdownRequested = true;
		}

		return run != null && Talkback != null && Talkback.Send(run, System.Text.Encoding.UTF8.GetBytes(word + "\n"));
	}

	// Reboot evidence for a connect-back guest (protocol
	// 5.6): the stream goes away, then the guest returns -
	// the stream rebinds, or fresh serial arrives.
	public async Task<bool> WaitGuestRebootAsync(Device device, int timeoutSeconds)
	{
		var run = device.ActiveRun;

		if (run == null)
			return false;

		var deadline = DateTimeOffset.Now + TimeSpan.FromSeconds(timeoutSeconds);
		var sawDrop = false;
		var serialAtDrop = 0L;

		while (DateTimeOffset.Now < deadline)
		{
			var bound = Talkback.IsBound(run);

			if (!bound && !sawDrop)
			{
				sawDrop = true;
				serialAtDrop = run.SerialBytes;
			}

			if (sawDrop && (bound || run.SerialBytes > serialAtDrop))
				return true;

			await Task.Delay(100);
		}

		return false;
	}

	// Shutdown evidence for a connect-back guest: the stream
	// disconnects and remains disconnected for a stable interval.
	public Task<bool> WaitGuestShutdownAsync(Device device, int timeoutSeconds)
		=> WaitGuestShutdownAsync(device, timeoutSeconds, TimeProvider.System);

	internal async Task<bool> WaitGuestShutdownAsync(Device device, int timeoutSeconds, TimeProvider clock)
	{
		var run = device.ActiveRun;

		if (run == null)
			return false;

		var started = clock.GetTimestamp();
		var timeout = TimeSpan.FromSeconds(timeoutSeconds);
		TimeSpan? disconnectedAt = null;
		var acknowledgedBeforeDeadline = false;

		while (true)
		{
			var elapsed = clock.GetElapsedTime(started);

			lock (run)
				acknowledgedBeforeDeadline |= elapsed < timeout && run.GuestShutdownAcknowledged;

			if (!Talkback.IsBound(run))
			{
				disconnectedAt ??= elapsed;

				// A delayed continuation must still observe already-established compliance.
				if (disconnectedAt.Value < timeout && acknowledgedBeforeDeadline
					&& elapsed - disconnectedAt.Value >= TimeSpan.FromMilliseconds(500))
					return true;
			}
			else
			{
				disconnectedAt = null;
			}

			if (elapsed >= timeout)
				return false;

			await Task.Delay(100);
		}
	}

	// A physical run has no child process whose exit finishes
	// it: when its guest is asked to shut down, the run closes
	// as guest-shutdown (protocol 5.6) once the request is out.
	public void CompleteGuestShutdown(Device device)
	{
		var run = device.ActiveRun;

		if (run != null && run.Physical && run.GuestShutdown)
			_ = FinishRunAsync(run, -1);
	}

	public string InstanceId => record?.InstanceId;

	public LabConfig Config { get; private set; }

	public DeviceRegistry Devices => registry;

	internal PowerSwitchStore HomePowerSwitches { get; private set; }

	internal IReadOnlyList<string> PowerSwitchNames() => HomePowerSwitches.Names;

	internal bool TryGetPowerSwitch(string name, out PowerSwitch powerSwitch)
	{
		powerSwitch = null;
		return !string.IsNullOrWhiteSpace(name) && HomePowerSwitches.TryGet(name, out powerSwitch);
	}

	internal bool TryResolvePowerSwitch(DeviceConfig config, out string name, out PowerSwitch powerSwitch)
	{
		name = config?.PowerDevice;
		return TryGetPowerSwitch(name, out powerSwitch);
	}

	internal void RecordSwitchPower(string name, bool on) => switchPowerStates[name] = on ? "on" : "off";

	internal string SwitchPowerState(string name) => switchPowerStates.TryGetValue(name, out var state) ? state : "unknown";

	internal void ForgetSwitchPower(string name) => switchPowerStates.TryRemove(name, out _);

	public LabLog Log => log;

	public Task Completion => completion.Task;

	internal void RequestProtocolShutdown(Session requester)
	{
		System.Threading.Interlocked.Exchange(ref shutdownRequested, 1);
		Session[] snapshot;

		lock (sessions)
			snapshot = sessions.ToArray();

		try
		{
			foreach (var session in snapshot)
			{
				try
				{
					session.SendLine(session == requester ? "OK lab shutting-down" : "* lab shutting-down");
				}
				catch (Exception exception) when (exception is IOException or ObjectDisposedException)
				{
					log.Write("session", $"session {session.Id}: could not send shutdown notification: {exception.Message}");
				}
			}
		}
		finally
		{
			RequestShutdown("protocol shutdown command");
		}
	}

	public void RequestShutdown(string reason)
	{
		System.Threading.Interlocked.Exchange(ref shutdownRequested, 1);

		try
		{
			log?.Write("lab", $"shutdown requested: {reason}");
		}
		finally
		{
			completion.TrySetResult();
		}
	}

	private void Startup(Action<int> beforeTcpBind)
	{
		Directory.CreateDirectory(options.Home);

		home = new LabHome(options.Home);

		// The instance record is the home lock (spec 16.3): a record
		// naming a live instance refuses the start; a stale record is
		// a crash remnant, reconciled by the Reconciler - which shuts
		// a recorded child down only when every signal agrees it is
		// the lab's own orphan, and never on a PID match alone.
		var previous = home.LoadInstanceRecord();

		if (previous != null && previous.IsLive())
			throw new LabException("home-locked", $"Home {options.Home} is held by live lab instance {previous.InstanceId} on port {previous.Port}.");

		// Opening truncates lab.log, so only after the home is known to be free.
		log = new LabLog(home.LogPath);

		if (previous != null)
		{
			log.Write("lab", $"stale instance record from {previous.InstanceId} (pid {previous.LabPid}) found; reconciling its {previous.Children.Count} recorded child(ren).");
			Reconciler.Reconcile(home, previous, log);
			home.ClearInstanceRecord();
		}

		using var process = System.Diagnostics.Process.GetCurrentProcess();

		record = new InstanceRecord
		{
			InstanceId = InstanceRecord.NewInstanceId(),
			Port = options.Port,
			LabPid = process.Id,
			LabStarted = process.StartTime,
		};

		home.SaveInstanceRecord(record);
		ownsInstanceRecord = true;

		Config = home.LoadLabConfig();
		HomePowerSwitches = new PowerSwitchStore(home, log);

		if (!options.NoTemplateLibrary)
			DeviceTemplates.Seed(home, log);

		registry = new DeviceRegistry(home, log);
		registry.Scan();

		foreach (var device in registry.Devices)
		{
			var name = device.Config?.PowerDevice;

			try
			{
				PowerDriver.ValidateConfig(this, device.Config);
			}
			catch (LabException exception) when (exception.Code == "bad-config")
			{
				log.Write("power-switch", $"Device {device.Name} references an invalid switch {name}.");
			}
		}

		LabIp = DetectLabIp();
		Pxe = new PxeService(this);

		// PXE serving exists for physical devices; a QEMU-only
		// lab never opens the ports.
		if (registry.Devices.Any(device => device.Config is { Kind: "physical" }))
			Pxe.EnsureStarted();

		// Bind (spec 4.4): loopback unless -bind says otherwise.
		var address = options.BindAddress == null
			? System.Net.IPAddress.Loopback
			: System.Net.IPAddress.Parse(options.BindAddress);

		const int maxEphemeralAttempts = 32;

		for (var attempt = 0; ; attempt++)
		{
			// TCP's ephemeral range can include ports excluded for UDP on Windows.
			var udp = new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Any, options.Port));
			var transferred = false;

			try
			{
				BoundPort = ((System.Net.IPEndPoint)udp.Client.LocalEndPoint).Port;
				beforeTcpBind?.Invoke(BoundPort);
				listener = new System.Net.Sockets.TcpListener(address, BoundPort);

				try
				{
					listener.Start();
				}
				catch (System.Net.Sockets.SocketException exception) when (options.Port == 0
					&& exception.SocketErrorCode is System.Net.Sockets.SocketError.AddressAlreadyInUse or System.Net.Sockets.SocketError.AccessDenied
					&& attempt + 1 < maxEphemeralAttempts)
				{
					listener.Stop();
					listener = null;
					log.Write("lab", $"TCP port {BoundPort} unavailable ({exception.SocketErrorCode}); retrying ephemeral port selection.");
					continue;
				}

				Talkback = new TalkbackListener(this, udp);
				transferred = true;
				break;
			}
			finally
			{
				if (!transferred)
					udp.Dispose();
			}
		}

		record.Port = BoundPort;
		home.SaveInstanceRecord(record);

		childMonitor = new System.Threading.Timer(_ => CheckQemuChildren(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
	}

	private async Task AcceptLoop()
	{
		try
		{
			while (!disposed)
			{
				var client = await listener.AcceptTcpClientAsync();
				var remoteEndpoint = client.Client.RemoteEndPoint?.ToString() ?? "unknown";
				var session = new Session(this, client, System.Threading.Interlocked.Increment(ref nextSessionId));
				AdmitSession(session);
				log.Write("session", $"connection accepted session={session.Id} from={remoteEndpoint}");
				ConnectionAccepted?.Invoke(session.Id, remoteEndpoint);
			}
		}
		catch (Exception exception) when (exception is System.Net.Sockets.SocketException or ObjectDisposedException)
		{
			// Listener stopped during teardown.
		}
	}

	// Registers a session and starts it: the greeting goes out
	// first, then its command loop (protocol 1.5).
	private void AdmitSession(Session session)
	{
		lock (sessions)
			sessions.Add(session);

		session.SendLine($"* lab ready tool=Mosa.Tool.Lab version={ToolVersion} instance={InstanceId} home={Channel.Quote(options.Home)} port={BoundPort}");
		_ = session.RunAsync();
	}

	// A session that never touches a socket: an in-memory pipe
	// whose client end the caller drives (startup scripts). The
	// session is a full session - selection, leases, feedback -
	// because a script is a client like any other (spec 17.3).
	internal Stream CreateLocalSession(out Session session)
	{
		var pipe = new DuplexPipe();
		session = new Session(this, pipe.ServerEnd, pipe.ServerEnd, System.Threading.Interlocked.Increment(ref nextSessionId));
		AdmitSession(session);
		return pipe.ClientEnd;
	}

	private async Task ShutDownDeviceAsync(Device device, bool abortRun)
	{
		var run = device.ActiveRun;

		if (abortRun && run != null)
		{
			run.PowerOffManaged = true;
			run.Aborted = true;
		}

		try
		{
			if (device.Config?.Kind == "physical"
				&& (abortRun || run != null || device.LastPowerAction == "on" || GuestBound(device)))
			{
				var complied = false;

				try
				{
					if (GuestBound(device) && SendGuestRequest(device, "shutdown"))
						complied = await WaitGuestShutdownAsync(device, ShutdownTimeoutSeconds);
				}
				catch (Exception exception) when (exception is IOException or System.Net.Sockets.SocketException
					or ObjectDisposedException or TimeoutException or OperationCanceledException)
				{
					log?.Write("teardown", $"device {device.Name}: guest request failed: {exception.Message}; attempting power-off.");
				}

				if (complied)
				{
					device.LastPowerAction = "off";
					log?.Write("teardown", $"device {device.Name}: guest acknowledged shutdown and disconnected.");
				}
				else
				{
					await PowerOffDeviceAsync(device);
				}
			}
			else if (device.Qemu?.IsRunning == true)
			{
				await PowerOffDeviceAsync(device);
			}
		}
		finally
		{
			if (abortRun && run != null)
				await FinishRunAsync(run, run.ExitCode ?? -1);
		}
	}

	private async Task ShutDownDevicesAsync(List<Exception> failures)
	{
		foreach (var device in registry?.Devices.ToArray() ?? Array.Empty<Device>())
		{
			try
			{
				await ShutDownDeviceAsync(device, false);
			}
			catch (Exception exception)
			{
				failures.Add(new IOException($"Device {device.Name} shutdown failed: {exception.Message}", exception));
			}
		}
	}

	[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1065:Do not raise exceptions in unexpected locations", Justification = "After all teardown actions, report incomplete device shutdown as LabException so the service exits with code 2 and retains its reconciliation record.")]
	public void Dispose()
	{
		if (disposed)
			return;

		var failures = new List<Exception>();

		childMonitor?.Dispose();

		if (registry != null)
		{
			lock (registry.SyncRoot)
			{
				disposed = true;

				foreach (var device in registry.Devices)
					ClearPowerOff(device);
			}

			Attempt(() => WaitForDeviceActionsAsync().GetAwaiter().GetResult());
		}
		else
		{
			disposed = true;
		}


		foreach (var device in registry?.Devices ?? Array.Empty<Device>())
			Attempt(() => ClearActivity(device));

		var runs = registry?.Devices.Select(device => device.ActiveRun).Where(run => run != null).ToArray() ?? Array.Empty<Run>();

		foreach (var run in runs)
		{
			lock (run)
			{
				if (!run.Finished)
					run.Aborted = true;
			}
		}

		Attempt(() => ShutDownDevicesAsync(failures).GetAwaiter().GetResult());

		foreach (var run in runs)
			Attempt(() => FinishRunAsync(run, run.ExitCode ?? -1).GetAwaiter().GetResult());

		foreach (var device in registry?.Devices.ToArray() ?? Array.Empty<Device>())
		{
			Attempt(() => device.SerialSource?.Dispose());
			Attempt(() => device.Qemu?.Dispose());
		}

		Attempt(() => Pxe?.Dispose());
		Attempt(() => Talkback?.Dispose());
		Attempt(() => listener?.Stop());
		Attempt(() => listener?.Dispose());

		Session[] snapshot;
		lock (sessions)
			snapshot = sessions.ToArray();

		foreach (var session in snapshot)
			Attempt(session.Dispose);

		foreach (var failure in failures.ToArray())
			Attempt(() => log?.Write("teardown", failure.ToString()));

		Attempt(() => log?.Dispose());

		if (failures.Count == 0)
		{
			Attempt(() =>
			{
				lock (instanceRecordSync)
				{
					if (ownsInstanceRecord && home != null && record != null)
					{
						var current = home.LoadInstanceRecord();

						if (current != null && current.InstanceId == record.InstanceId)
							home.ClearInstanceRecord();

						ownsInstanceRecord = false;
					}
				}
			});
		}

		completion.TrySetResult();

		if (failures.Count != 0)
			throw new LabException("teardown-incomplete", string.Join("; ", failures.Select(failure => failure.Message)));

		void Attempt(Action action)
		{
			try
			{
				action();
			}
			catch (Exception exception)
			{
				failures.Add(exception);
			}
		}
	}
}
