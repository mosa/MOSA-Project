// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.IO.Pipes;
using System.Net;
using System.Net.Sockets;
using Mosa.Compiler.Common;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.MosaTypeSystem;
using Mosa.Utility.Configuration;
using Mosa.Utility.Launcher;
using Mosa.Utility.UnitTests.DebugEngine;

namespace Mosa.Utility.UnitTests;

public delegate void OutputStatusDelegate(string status);

public class UnitTestEngine : IDisposable
{
	#region Constants

	private struct Constant
	{
		public const int MaxSentQueue = 10000;
		public const int MaxSendBatch = 1000;
		public const int MinSendBatch = 200;
		public const int ConnectionDelay = 150;
		public const int MaxConnectionErrors = 20;
		public const int MinimumTestsPerWorker = 1000;
		public const int MaxAutomaticWorkers = 8;
	}

	#endregion Constants

	#region Public Methods

	public bool IsAborted => Aborted;

	public string CompilationFailure { get; private set; }

	public TypeSystem TypeSystem { get; internal set; }

	public MosaLinker Linker { get; internal set; }

	#endregion Public Methods

	#region Private Data Members

	protected DebugServerEngine DebugServerEngine;
	protected Starter Starter;
	protected Process Process;

	private readonly OutputStatusDelegate RunOutputStatus;
	private OutputStatusDelegate OutputStatus;
	private readonly Func<CompilerHooks> CompilerHooksFactory;

	private MosaSettings MosaSettings = new();

	private sealed class RunState
	{
		public readonly Queue<UnitTest> Queue = new();
		public readonly List<UnitTestEngine> Workers = new();
		public readonly Stopwatch Stopwatch = new();
		public volatile bool Aborted;
		public volatile bool Stopping;
		public int Errors;
		public int ConnectionErrors;
		public int Completed;
		public int Total;
		public int LastProgressSecond = -1;
	}

	private readonly RunState State = new();
	private readonly object _lock = new();
	private readonly Queue<UnitTest> RetryQueue = new();
	private readonly Dictionary<int, UnitTest> Active = new();
	private int WorkerNumber;
	private int WorkerCount = 1;
	private bool IsWorker;
	private bool Unavailable;
	private volatile bool Ready;
	private bool SendFailed;
	private int SendOneCount;
	private int WorkerCompleted;
	private int DisposeReported;
	private Thread ProcessThread;
	private TcpListener WorkerListener;
	private QemuBootMonitor BootMonitor;
	private readonly Stopwatch Stopwatch = new();
	private WatchDog WatchDog;

	private Queue<UnitTest> Queue => State.Queue;
	private bool Aborted { get => State.Aborted; set => State.Aborted = value; }
	private bool Stopping { get => State.Stopping; set => State.Stopping = value; }
	private int Errors { get => State.Errors; set => State.Errors = value; }
	private int ConnectionErrors { get => State.ConnectionErrors; set => State.ConnectionErrors = value; }

	#endregion Private Data Members

	public UnitTestEngine(MosaSettings mosaSettings, OutputStatusDelegate outputStatus, Func<CompilerHooks> compilerHooksFactory = null)
	{
		RunOutputStatus = outputStatus;
		OutputStatus = outputStatus;
		CompilerHooksFactory = compilerHooksFactory;

		MosaSettings.LoadAppLocations();
		MosaSettings.SetDefaultSettings();
		MosaSettings.Merge(mosaSettings);
		MosaSettings.NormalizeSettings();
		MosaSettings.ResolveDefaults();
		UnitTestRunner.ValidatePlatform(MosaSettings);
		SetRequiredSettings();
		MosaSettings.ResolveFileAndPathSettings();
		MosaSettings.AddStandardPlugs();
		MosaSettings.ExpandSearchPaths();

		WorkerCount = ResolveWorkerCount(MosaSettings.UnitTestWorkers);

		if (MosaSettings.Platform == "x64")
			OutputStatus("WARNING: The x64 test runner is experimental; runtime initialization, allocation, and exception handling are incomplete.");
		else if (MosaSettings.Platform == "ARM32")
			OutputStatus("WARNING: The ARM32 test runner is experimental; runtime and exception support are incomplete.");

		Initialize();
	}

	private UnitTestEngine(UnitTestEngine owner, int workerNumber)
	{
		State = owner.State;
		IsWorker = true;
		WorkerNumber = workerNumber;
		WorkerCount = owner.WorkerCount;
		RunOutputStatus = owner.RunOutputStatus;
		OutputStatus = message => RunOutputStatus($"[Worker {workerNumber}] {message}");
		CompilerHooksFactory = owner.CompilerHooksFactory;
		MosaSettings.Merge(owner.MosaSettings.Settings.Clone());
	}

	public static int ResolveWorkerCount(string value)
	{
		if (string.Equals(value, "auto", StringComparison.OrdinalIgnoreCase))
			return GetAutomaticWorkerCount();
		if (!int.TryParse(value, out var count) || count < 0 || count > Environment.ProcessorCount)
			throw new ArgumentException($"Unit test workers must be '0', 'auto', or a number between 1 and {Environment.ProcessorCount}.");
		return count == 0 ? GetAutomaticWorkerCount() : count;
	}

	private static int GetAutomaticWorkerCount()
	{
		return Math.Min(Environment.ProcessorCount, Constant.MaxAutomaticWorkers);
	}

	public static int ResolveWorkerCount(string value, int testCount)
	{
		var requestedWorkerCount = ResolveWorkerCount(value);
		var workersForWorkload = Math.Max(1, testCount / Constant.MinimumTestsPerWorker);
		return Math.Min(requestedWorkerCount, workersForWorkload);
	}

	private void SetRequiredSettings()
	{
		MosaSettings.BaseAddress = 0x00500000;
		MosaSettings.EmitBinary = true;
		MosaSettings.PlugKernel = true;
		MosaSettings.PlugKorlib = true;
		MosaSettings.Emulator = "qemu";
		MosaSettings.EmulatorMemory = MosaSettings.Platform == "x64" ? 512 : 128;
		MosaSettings.EmulatorCores = 1;
		MosaSettings.Launcher = true;
		MosaSettings.LauncherStart = false;
		MosaSettings.LauncherExit = true;
		MosaSettings.TraceLevel = 0;
		MosaSettings.NormalizeSettings();

		if (MosaSettings.Platform == "ARM32")
			MosaSettings.ImageFormat = "bin";

		if (MosaSettings.Platform == "x64")
		{
			MosaSettings.ImageFirmware = "uefi";
			if (MosaSettings.UnitTestFuzzy && MosaSettings.DiskBlocks == 0)
				MosaSettings.DiskBlocks = 524288;
		}

		MosaSettings.AddSourceFile($"Mosa.UnitTests.BareMetal.{MosaSettings.Platform}.dll");
		MosaSettings.AddSourceFile("Mosa.UnitTests.dll");
		if (MosaSettings.UnitTestFuzzy)
			MosaSettings.AddSourceFile("Mosa.UnitTests.Fuzzy.dll");

		MosaSettings.AddSearchPath(AppContext.BaseDirectory);
	}

	private void Initialize()
	{
		CompilationFailure = null;
		Aborted = !Compile();
	}

	private void StartWorkers()
	{
		var automaticWorkers = string.Equals(MosaSettings.UnitTestWorkers, "auto", StringComparison.OrdinalIgnoreCase)
			|| (int.TryParse(MosaSettings.UnitTestWorkers, out var requestedWorkers) && requestedWorkers == 0);
		var supportsParallelMode = MosaSettings.Platform == "x86" && MosaSettings.EmulatorSerial == "tcpserver"
			&& !MosaSettings.EmulatorGDB && !MosaSettings.LauncherSerial && !MosaSettings.LauncherTest && !MosaSettings.LaunchDebugger && !MosaSettings.LaunchGDB;
		var isLoopback = MosaSettings.EmulatorSerialHost == "127.0.0.1" || string.Equals(MosaSettings.EmulatorSerialHost, "localhost", StringComparison.OrdinalIgnoreCase);
		if (WorkerCount > 1 && automaticWorkers && (!supportsParallelMode || !isLoopback))
		{
			OutputStatus("Automatic worker selection: using one worker because parallel execution is not supported with the current settings.");
			WorkerCount = 1;
		}

		if (WorkerCount > 1 && !supportsParallelMode)
			throw new NotSupportedException("Multiple unit test workers currently require x86, TCP server serial, and no debugger or launcher monitor.");
		if (WorkerCount > 1 && !isLoopback)
			throw new NotSupportedException("Multiple unit test workers require a loopback serial host.");

		WorkerNumber = 1;
		State.Workers.Add(this);
		for (var index = 1; index < WorkerCount; index++)
			State.Workers.Add(new UnitTestEngine(this, index + 1));

		if (WorkerCount > 1)
		{
			RunOutputStatus($"Using {WorkerCount} QEMU workers.");
			OutputStatus = message => RunOutputStatus($"[Worker {WorkerNumber}] {message}");
		}

		State.Stopwatch.Start();
		var started = new List<Thread>();
		try
		{
			foreach (var worker in State.Workers)
			{
				worker.ProcessThread = new Thread(worker.ProcessQueueLaunch)
				{
					Name = $"ProcessQueue-{worker.WorkerNumber}",
					IsBackground = true
				};
				worker.ProcessThread.Start();
				started.Add(worker.ProcessThread);
			}
		}
		catch
		{
			Stopping = true;
			foreach (var thread in started)
				thread.Join();
			throw;
		}
	}

	private void ProcessQueueLaunch()
	{
		WatchDog = new WatchDog(MosaSettings.TimeOut);

		try
		{
			ProcessQueue();
		}
		catch (ThreadAbortException)
		{
			return;
		}
		catch (Exception e)
		{
			OutputStatus(e.ToString());
			Aborted = true;
		}
		finally
		{
			try
			{
				KillVirtualMachine();
			}
			catch (Exception e)
			{
				OutputStatus($"ERROR: Unable to terminate QEMU: {e}");
				Aborted = true;
			}
		}
	}

	public void Terminate()
	{
		Dispose();
	}

	private void ProcessQueue()
	{
		if (Aborted)
			return;

		Stopwatch.Start();
		if (!StartEngine())
		{
			if (!Stopping)
				RetireWorker();
			return;
		}

		while (!Aborted && !Stopping)
		{
			CheckEngine();

			lock (Queue)
			{
				if (Aborted || Stopping || Unavailable)
					return;

				if (Active.Count == 0)
					WatchDog.Restart();

				var source = RetryQueue.Count > 0 ? RetryQueue : Queue;
				var limit = WorkerCount > 1 ? Constant.MaxSendBatch : Constant.MaxSentQueue;
				var count = Math.Min(Constant.MaxSendBatch, source.Count);
				count = Math.Min(count, limit - Active.Count);

				if (MosaSettings.Platform == "ARM32" && Active.Count != 0)
					count = 0;
				else if (MosaSettings.Platform != "ARM32" && count < Constant.MinSendBatch && SendOneCount == 0 && source.Count > Constant.MinSendBatch)
					count = 0;

				if (count > 0 && (SendOneCount > 0 || source == RetryQueue))
					count = Active.Count == 0 ? 1 : 0;

				Send(source, count);

				if (count == 1 && SendOneCount > 0)
					SendOneCount--;

				Monitor.Wait(Queue, 100);
			}
		}
	}

	private void Send(Queue<UnitTest> source, int count)
	{
		if (count <= 0)
			return;

		//OutputStatus($"Batch: {count}");

		var messages = new List<UnitTest>(count);

		for (int i = 0; i < count; ++i)
		{
			var message = source.Dequeue();

			Active.Add(message.UnitTestID, message);

			messages.Add(message);
		}

		try
		{
			DebugServerEngine.Send(messages);
		}
		catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException)
		{
			OutputStatus($"ERROR: Sending unit tests failed: {e.Message}");
			SendFailed = true;
		}
	}

	public List<UnitTest> PrepareUnitTests(List<UnitTestInfo> discoveredUnitTests)
	{
		if (MosaSettings.Platform == "ARM32")
			UnitTestRunner.ValidateArm32Selection(discoveredUnitTests);

		var unitTests = new List<UnitTest>(discoveredUnitTests.Count);
		var methods = new Dictionary<System.Reflection.MethodInfo, LinkerMethodInfo>();

		var id = 0;

		foreach (var unitTestInfo in discoveredUnitTests)
		{
			if (!methods.TryGetValue(unitTestInfo.MethodInfo, out var linkerMethodInfo))
			{
				try
				{
					linkerMethodInfo = UnitTests.Linker.GetMethodInfo(TypeSystem, Linker, unitTestInfo);
					methods.Add(unitTestInfo.MethodInfo, linkerMethodInfo);
				}
				catch (Exception)
				{
					OutputStatus($"ERROR: Unable to resolve method: {unitTestInfo.FullMethodName}");

					throw;
				}
			}

			var unitTest = new UnitTest(unitTestInfo, linkerMethodInfo);

			unitTest.SerializedUnitTest = UnitTestSerializer.SerializeUnitTestMessage(unitTest, MosaSettings.Platform == "x64" ? 8 : 4, MosaSettings.Platform == "ARM32");
			unitTest.UnitTestID = ++id;

			unitTests.Add(unitTest);
		}

		return unitTests;
	}

	public void QueueUnitTests(List<UnitTest> unitTests)
	{
		lock (Queue)
		{
			State.Completed = 0;
			State.Total = 0;
			State.LastProgressSecond = -1;

			foreach (var unitTest in unitTests)
			{
				if (unitTest.Status == UnitTestStatus.Skipped)
					continue;

				Queue.Enqueue(unitTest);
				State.Total++;
			}

			Monitor.PulseAll(Queue);
		}

		WorkerCount = ResolveWorkerCount(MosaSettings.UnitTestWorkers, State.Total);
		StartWorkers();
	}

	public void WaitUntilComplete()
	{
		lock (Queue)
		{
			while (!Aborted && !Stopping && (Queue.Count != 0 || State.Workers.Any(worker => worker.Active.Count != 0 || worker.RetryQueue.Count != 0)))
				Monitor.Wait(Queue, 100);
		}
	}

	private void NotifyEvent(CompilerEvent compilerEvent, string message, int threadID)
	{
		if (compilerEvent == CompilerEvent.Exception)
		{
			if (string.IsNullOrWhiteSpace(CompilationFailure))
				CompilationFailure = message;
			else if (!string.IsNullOrWhiteSpace(message) && !string.Equals(CompilationFailure, message, StringComparison.Ordinal))
				CompilationFailure = $"{CompilationFailure}{Environment.NewLine}{message}";
		}

		if (!CompilerHooks.IsStandardNotifyEvent(compilerEvent))
			return;

		if (compilerEvent == CompilerEvent.Diagnostic && !MosaSettings.Diagnostic)
			return;

		OutputStatus(CompilerHooks.GetStandardNotifyEventStatus(compilerEvent, message));
	}

	public bool Compile()
	{
		Stopwatch.Restart();
		CompilationFailure = null;

		var compilerHook = CreateCompilerHook();

		try
		{
			var builder = new Builder(MosaSettings, compilerHook);

			builder.Build();

			Linker = builder.Linker;
			TypeSystem = builder.TypeSystem;

			MosaSettings = builder.MosaSettings; // Switch to builder settings

			return builder.IsSucccessful;
		}
		catch (CompilerException ex)
		{
			CompilationFailure ??= ex.ToString();
			OutputStatus($"ERROR: {CompilationFailure}");
			return false;
		}
		catch (Exception ex)
		{
			CompilationFailure ??= ex.ToString();
			OutputStatus($"ERROR: {CompilationFailure}");
			return false;
		}
	}

	private CompilerHooks CreateCompilerHook()
	{
		var compilerHooks = CompilerHooksFactory?.Invoke() ?? new CompilerHooks();

		compilerHooks.NotifyEvent ??= NotifyEvent;
		compilerHooks.NotifyProgress ??= NotifyProgress;
		compilerHooks.NotifyStatus ??= NotifyStatus;

		return compilerHooks;
	}

	private void NotifyProgress(int totalMethods, int completedMethods)
	{
	}

	private void NotifyStatus(string status)
	{
		OutputStatus($"{status}");
	}

	public bool LaunchVirtualMachine()
	{
		Process = null;
		if (MosaSettings.Platform == "x86")
			BootMonitor = new QemuBootMonitor();

		if (WorkerCount > 1)
		{
			WorkerListener = new TcpListener(IPAddress.Loopback, 0);
			WorkerListener.Start();
			MosaSettings.EmulatorSerial = "tcpclient";
			MosaSettings.EmulatorSerialHost = "127.0.0.1";
			MosaSettings.EmulatorSerialPort = (ushort)((IPEndPoint)WorkerListener.LocalEndpoint).Port;
		}

		if (Starter == null)
		{
			var compilerHook = CreateCompilerHook();

			Starter = new Starter(MosaSettings, compilerHook)
			{
				CaptureStandardError = true,
				ConfigureProcessStartInfo = startInfo =>
				{
					if (WorkerCount > 1)
						startInfo.Arguments += " -snapshot";
					BootMonitor?.Configure(startInfo);
					QemuSupervisor.Configure(startInfo);
				}
			};

			MosaSettings = Starter.MosaSettings; // Switch to starter settings
		}

		if (!Starter.Launch())
			return false;

		if (Starter.Process == null)
			return false;

		Process = Starter.Process;

		if (Starter.Process.HasExited)
		{
			OutputStatus($"ERROR: Virtual machine exited during startup (exit code {Starter.Process.ExitCode}).");
			return false;
		}

		return true;
	}

	public bool ConnectToDebugEngine()
	{
		if (DebugServerEngine == null)
		{
			DebugServerEngine = new DebugServerEngine(MosaSettings.Platform == "x64" || MosaSettings.Platform == "ARM32",
				synchronizeX86Startup: MosaSettings.Platform == "x86");
			DebugServerEngine.SetDispatch(MessageCallBack);
		}

		Thread.Sleep(50); // small delay to let emulator launch

		var watchdog = new WatchDog(MosaSettings.ConnectionTimeOut);
		string connectionError = null;

		while (!Stopping && !watchdog.IsTimedOut)
		{
			if (Process != null && Process.HasExited)
			{
				OutputStatus($"ERROR: Virtual machine exited before the debug connection was established (exit code {Process.ExitCode}).");
				return false;
			}

			try
			{
				Connect();

				if (DebugServerEngine.IsConnected)
				{
					return true;
				}
			}
			catch (SocketException e)
			{
				connectionError = e.Message;
			}
			catch (IOException e)
			{
				connectionError = e.Message;
			}
			catch (TimeoutException e)
			{
				connectionError = e.Message;
			}

			Thread.Sleep(10);
		}

		if (connectionError != null && !Stopping)
		{
			var endpoint = MosaSettings.EmulatorSerial == "pipe" ? MosaSettings.EmulatorSerialPipe : $"{MosaSettings.EmulatorSerialHost}:{MosaSettings.EmulatorSerialPort}";
			OutputStatus($"ERROR: Debug connection to {endpoint} failed: {connectionError}");
		}

		return false;
	}

	private void Connect()
	{
		DebugServerEngine.Stream = null;

		switch (MosaSettings.EmulatorSerial)
		{
			case "tcpserver":
				{
					var client = new TcpClient(MosaSettings.EmulatorSerialHost, MosaSettings.EmulatorSerialPort);
					DebugServerEngine.Stream = new DebugNetworkStream(client.Client, true);
					break;
				}

			case "tcpclient" when WorkerCount > 1:
				{
					if (!WorkerListener.Pending())
						break;
					var client = WorkerListener.AcceptTcpClient();
					client.NoDelay = true;
					WorkerListener.Stop();
					WorkerListener = null;
					DebugServerEngine.Stream = new DebugNetworkStream(client.Client, true);
					break;
				}

			case "pipe":
				{
					var pipeStream = new NamedPipeClientStream(".", MosaSettings.EmulatorSerialPipe, PipeDirection.InOut);
					var connected = false;
					try
					{
						pipeStream.Connect(100);
						DebugServerEngine.Stream = pipeStream;
						connected = true;
					}
					finally
					{
						if (!connected)
							pipeStream.Dispose();
					}
					break;
				}
		}
	}

	private void KillVirtualMachine()
	{
		WorkerListener?.Stop();
		WorkerListener = null;
		BootMonitor?.Dispose();
		BootMonitor = null;
		if (Process == null)
			return;

		DebugServerEngine?.Disconnect();

		Process.StandardInput.Close();
		if (!Process.WaitForExit(8000))
		{
			OutputStatus("ERROR: QEMU supervisor did not exit; terminating its process tree.");
			try
			{
				Process.Kill(true);
			}
			catch (InvalidOperationException) when (Process.HasExited)
			{
			}
			Process.WaitForExit();
		}

		Process.Dispose();
		Process = null;
	}

	internal static int ResolveReadyTimeout(string platform, int connectionTimeout) => platform switch
	{
		"x86" => Math.Max(connectionTimeout, 60000),
		"x64" => Math.Max(connectionTimeout, 120000),
		_ => connectionTimeout
	};

	private bool WaitForReady()
	{
		var watchdog = new WatchDog(ResolveReadyTimeout(MosaSettings.Platform, MosaSettings.ConnectionTimeOut));

		while (!Aborted && !Stopping && !watchdog.IsTimedOut)
		{
			if (Ready)
			{
				WatchDog.Restart();
				return true;
			}

			if (Process == null || Process.HasExited || !DebugServerEngine.IsConnected)
				return false;

			Thread.Sleep(1);
		}

		return false;
	}

	public bool StartEngine()
	{
		lock (_lock)
		{
			for (var attempt = 0; !Aborted && !Stopping && attempt < MosaSettings.MaxAttempts; attempt++)
			{
				// OutputStatus("Starting Engine");

				if (StartEngineEx())
				{
					return true;
				}
				else
				{
					if (Stopping)
						return false;
					OutputStatus("ERROR: Engine start failed!");

					if (WorkerCount == 1)
						MosaSettings.EmulatorSerialPort++;
					KillVirtualMachine();
				}

				Thread.Sleep(Constant.ConnectionDelay);
			}

			return false;
		}
	}

	private bool StartEngineEx()
	{
		Ready = false;

		if (LaunchVirtualMachine())
		{
			// OutputStatus("Virtual machine launched");
		}
		else
		{
			OutputStatus("ERROR: Unable to launch virtual machine");
			return false;
		}

		if (ConnectToDebugEngine())
		{
			OutputStatus("Connected!");
		}
		else
		{
			if (!Stopping)
				OutputStatus("ERROR: Unable to connect");
			return false;
		}

		if (WaitForReady())
		{
			OutputStatus("Ready!");
			WatchDog.Restart();
		}
		else
		{
			if (!Stopping)
			{
				OutputStatus("ERROR: No ready signal received");
				OutputStatus($"ERROR: {DebugServerEngine.ReceiveDiagnostics}");
				if (Process != null && Process.HasExited)
					OutputStatus($"ERROR: Virtual machine exited while waiting for ready (exit code {Process.ExitCode}).");
				else
					BootMonitor?.Report(OutputStatus);
			}
			return false;
		}

		return true;
	}

	private void CheckEngine()
	{
		var restart = false;
		var sendFailed = SendFailed;

		lock (_lock)
		{
			if (Aborted)
				return;

			if (sendFailed)
			{
				SendFailed = false;
				restart = true;
			}
			else if (Process == null)
			{
				OutputStatus("ERROR: Process not started");
				restart = true;
			}

			// Has VM exited? If yes, restart
			else if (Process.HasExited)
			{
				OutputStatus("ERROR: Virtual machine process terminated");
				restart = true;
			}

			// Have communications been terminated? If yes, restart
			else if (!DebugServerEngine.IsConnected)
			{
				OutputStatus("ERROR: Connection lost");
				restart = true;
			}

			else if (WatchDog.IsTimedOut)
			{
				lock (Queue)
				{
					if (Active.Count != 0)
					{
						OutputStatus("ERROR: Timed out");
						restart = true;
					}
				}
			}

			if (!restart)
				return;

			KillVirtualMachine();
			lock (Queue)
			{
				ConnectionErrors++;
				SendOneCount = 5;

				if (Active.Count == 1 && !sendFailed)
				{
					var test = Active.Values.First();
					test.Status = UnitTestStatus.FailedByCrash;
					OutputStatus($"ERROR: {UnitTestSerializer.FormatUnitTestResult(test)}");
					Errors++;
					State.Completed++;
					WorkerCompleted++;
					Active.Clear();
					if (MosaSettings.UnitTestFailFast)
						CancelOutstanding();
				}
				else
				{
					foreach (var test in Active.Values)
						RetryQueue.Enqueue(test);
					Active.Clear();
				}

				CheckAbort();
				Monitor.PulseAll(Queue);
			}

			if (!Aborted && !Stopping)
			{
				OutputStatus("Re-starting engine...");
				if (WorkerCount == 1)
					MosaSettings.EmulatorSerialPort++;
				if (!StartEngine() && !Stopping)
					RetireWorker();
			}
		}
	}

	private void RetireWorker()
	{
		lock (Queue)
		{
			Unavailable = true;
			var replacement = State.Workers.FirstOrDefault(worker => !worker.Unavailable);
			if (replacement == null)
			{
				OutputStatus("ERROR: No QEMU workers remain available; testing cannot continue.");
				Aborted = true;
			}
			else
			{
				OutputStatus($"WARNING: QEMU restart attempts exhausted; remaining tests will continue on available workers. Outstanding tests transferred to worker {replacement.WorkerNumber}.");
				foreach (var test in Active.Values)
					replacement.RetryQueue.Enqueue(test);
				Active.Clear();
				while (RetryQueue.Count != 0)
					replacement.RetryQueue.Enqueue(RetryQueue.Dequeue());
			}
			Monitor.PulseAll(Queue);
		}
	}

	private void MessageCallBack(Stream source, int id, ulong data)
	{
		if (id == 0)
		{
			if (source == DebugServerEngine.Stream)
				Ready = true;
			return;
		}

		lock (Queue)
		{
			if (source != DebugServerEngine.Stream || Aborted || Stopping || Unavailable)
				return;

			// Fail-fast cancels the rest of the batch, whose responses can still arrive.
			if (MosaSettings.UnitTestFailFast && Errors != 0)
				return;

			WatchDog.Restart();

			var unittest = Active[id];
			unittest.SerializedResult = data;

			Active.Remove(id);

			State.Completed++;
			WorkerCompleted++;

			if ((MosaSettings.Diagnostic || MosaSettings.Platform == "ARM32") && State.Stopwatch.Elapsed.TotalSeconds >= 1)
			{
				var elapsedSeconds = (int)State.Stopwatch.Elapsed.TotalSeconds;
				var interval = MosaSettings.Diagnostic ? 1 : 10;

				if (elapsedSeconds >= interval && (State.LastProgressSecond < 0 || elapsedSeconds - State.LastProgressSecond >= interval))
				{
					State.LastProgressSecond = elapsedSeconds;

					var percentage = State.Total > 0 ? (State.Completed * 100.0) / State.Total : 0;
					var rate = State.Completed / State.Stopwatch.Elapsed.TotalSeconds;

					OutputStatus($"[Unit Tests] Count: {State.Completed} ({percentage:F1}%) | Elapsed: {elapsedSeconds} secs ({rate:F1}/s)");
				}
			}

			UnitTestSerializer.ParseResultData(unittest, data);

			if (Equals(unittest.Expected, unittest.Result))
			{
				unittest.Status = UnitTestStatus.Passed;
			}
			else
			{
				unittest.Status = UnitTestStatus.Failed;

				OutputStatus($"ERROR: {UnitTestSerializer.FormatUnitTestResult(unittest)}");

				Errors++;

				if (MosaSettings.UnitTestFailFast)
					CancelOutstanding();

				CheckAbort();
			}

			Monitor.PulseAll(Queue);
		}
	}

	private void CancelOutstanding()
	{
		Queue.Clear();
		foreach (var worker in State.Workers)
		{
			worker.RetryQueue.Clear();
			foreach (var active in worker.Active.Values)
				active.Status = UnitTestStatus.Skipped;
			worker.Active.Clear();
		}
	}

	private void CheckAbort()
	{
		if (Errors >= MosaSettings.MaxErrors || ConnectionErrors >= Constant.MaxConnectionErrors)
		{
			Aborted = true;
		}
	}

	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}

	protected virtual void Dispose(bool disposing)
	{
		if (!disposing)
			return;

		Stopping = true;
		lock (Queue)
			Monitor.PulseAll(Queue);

		if (!IsWorker)
		{
			foreach (var worker in State.Workers)
			{
				if (worker.ProcessThread != null && Thread.CurrentThread != worker.ProcessThread)
					worker.ProcessThread.Join();
			}
			WorkerListener?.Dispose();
			WorkerListener = null;
			if (WorkerCount > 1 && Interlocked.Exchange(ref DisposeReported, 1) == 0)
			{
				foreach (var worker in State.Workers)
					RunOutputStatus($"[Worker {worker.WorkerNumber}] Completed: {worker.WorkerCompleted}");
			}
		}

		BootMonitor?.Dispose();
		BootMonitor = null;
	}
}
