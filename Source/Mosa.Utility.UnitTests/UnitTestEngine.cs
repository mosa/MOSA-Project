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
	private readonly IPEndPoint PhysicalEndpoint;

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
	private bool ExpectedTerminationCompleted;
	private bool TerminationDrained;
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

	public UnitTestEngine(MosaSettings mosaSettings, OutputStatusDelegate outputStatus, Func<CompilerHooks> compilerHooksFactory = null, IPEndPoint physicalEndpoint = null)
	{
		RunOutputStatus = outputStatus;
		OutputStatus = outputStatus;
		CompilerHooksFactory = compilerHooksFactory;
		PhysicalEndpoint = physicalEndpoint;

		MosaSettings.LoadAppLocations();
		MosaSettings.SetDefaultSettings();
		MosaSettings.Merge(mosaSettings);
		MosaSettings.NormalizeSettings();
		MosaSettings.ResolveDefaults();
		UnitTestRunner.ValidatePlatform(MosaSettings);
		if (PhysicalEndpoint != null && (MosaSettings.Platform != "x86" || MosaSettings.ImageFormat != "img" || MosaSettings.ImageFirmware != "bios"))
			throw new NotSupportedException("Physical unit-test transport currently requires x86 and a BIOS IMG disk image.");
		SetRequiredSettings();
		MosaSettings.ResolveFileAndPathSettings();
		MosaSettings.AddStandardPlugs();
		MosaSettings.ExpandSearchPaths();

		WorkerCount = ResolveWorkerCount(MosaSettings.UnitTestWorkers);

		if (MosaSettings.Platform == "x64")
			OutputStatus("WARNING: The x64 test runner is experimental; runtime initialization, allocation, and exception handling are incomplete.");
		else if (MosaSettings.Platform == "ARM32")
			OutputStatus("WARNING: The ARM32 test runner is experimental; runtime and exception support are incomplete.");
		else if (MosaSettings.Platform == "ARM64")
			OutputStatus("WARNING: The ARM64 test runner is experimental; compiler, runtime, and exception support are incomplete.");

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
		MosaSettings.EmulatorMemory = MosaSettings.Platform is "x64" or "ARM64" ? 512 : 128;
		MosaSettings.EmulatorCores = 1;
		MosaSettings.Launcher = true;
		MosaSettings.LauncherStart = false;
		MosaSettings.LauncherExit = true;
		MosaSettings.TraceLevel = 0;
		MosaSettings.NormalizeSettings();

		if (MosaSettings.Platform == "ARM32")
			MosaSettings.ImageFormat = "bin";

		if (MosaSettings.Platform is "x64" or "ARM64")
		{
			MosaSettings.ImageFirmware = "uefi";
			if (MosaSettings.Platform == "ARM64")
				MosaSettings.ImageFormat = "img";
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
		var supportsParallelMode = MosaSettings.EmulatorSerial == "tcpserver"
			&& !MosaSettings.EmulatorGDB && !MosaSettings.LauncherSerial && !MosaSettings.LauncherTest && !MosaSettings.LaunchDebugger && !MosaSettings.LaunchGDB;
		var isLoopback = MosaSettings.EmulatorSerialHost == "127.0.0.1" || string.Equals(MosaSettings.EmulatorSerialHost, "localhost", StringComparison.OrdinalIgnoreCase);

		if (WorkerCount > 1 && automaticWorkers && (!supportsParallelMode || !isLoopback))
		{
			OutputStatus("Automatic worker selection: using one worker because parallel execution is not supported with the current settings.");
			WorkerCount = 1;
		}

		if (WorkerCount > 1 && !supportsParallelMode)
			throw new NotSupportedException("Multiple unit test workers currently require TCP server serial and no debugger or launcher monitor.");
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

		if (MosaSettings.Diagnostic)
			RunOutputStatus($"[Unit Tests] Count: 0 / {State.Total} | Elapsed: 0 secs");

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

		while (!Aborted && !Stopping && !TerminationDrained)
		{
			CheckEngine();

			lock (Queue)
			{
				if (Aborted || Stopping || Unavailable)
					return;
				if (ExpectedTerminationCompleted)
				{
					Monitor.Wait(Queue, 100);
					continue;
				}

				if (Active.Count == 0)
					WatchDog.Restart();

				var source = RetryQueue.Count > 0 ? RetryQueue : Queue;
				var limit = WorkerCount > 1 ? Constant.MaxSendBatch : Constant.MaxSentQueue;
				var count = Math.Min(Constant.MaxSendBatch, source.Count);
				count = Math.Min(count, limit - Active.Count);
				var terminationBoundary = false;
				if (Active.Values.Any(test => test.ExpectsTermination))
					count = 0;
				else
					count = ResolveSendCount(source, count, Active.Count == 0, out terminationBoundary);

				if (PhysicalEndpoint != null)
					count = Active.Count == 0 ? Math.Min(count, 1) : 0;
				else if (MosaSettings.Platform is "ARM32" or "ARM64" && Active.Count != 0)
					count = 0;
				else if (!terminationBoundary && MosaSettings.Platform is not ("ARM32" or "ARM64") && count < Constant.MinSendBatch && SendOneCount == 0 && source.Count > Constant.MinSendBatch)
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

	private static int ResolveSendCount(Queue<UnitTest> source, int count, bool canStartTermination, out bool terminationBoundary)
	{
		var index = 0;
		terminationBoundary = false;
		foreach (var test in source)
		{
			if (index == count)
				break;
			if (test.ExpectsTermination)
			{
				terminationBoundary = true;
				return index == 0 ? canStartTermination ? 1 : 0 : index;
			}
			index++;
		}

		return count;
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
			if (!DebugServerEngine.Send(messages))
				throw new IOException("The unit-test serial transport is disconnected.");
		}
		catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException)
		{
			OutputStatus($"ERROR: Sending unit tests failed: {e.Message}");
			SendFailed = true;
		}
	}

	public List<UnitTest> PrepareUnitTests(List<UnitTestInfo> discoveredUnitTests)
	{
		if (MosaSettings.Platform is "ARM32" or "ARM64")
			UnitTestRunner.ValidateARMSelection(discoveredUnitTests, MosaSettings.Platform);

		var unitTests = new List<UnitTest>(discoveredUnitTests.Count);
		var methods = new Dictionary<System.Reflection.MethodInfo, LinkerMethodInfo>();

		var id = 0;

		foreach (var unitTestInfo in discoveredUnitTests)
		{
			var unitTest = new UnitTest(unitTestInfo, null, MosaSettings.Platform);

			// Platform-excluded tests have no target method to resolve or serialize.
			if (unitTest.Status != UnitTestStatus.Skipped)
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

				unitTest = new UnitTest(unitTestInfo, linkerMethodInfo, MosaSettings.Platform);
				unitTest.SerializedUnitTest = UnitTestSerializer.SerializeUnitTestMessage(unitTest, MosaSettings.Platform is "x64" or "ARM64" ? 8 : 4, MosaSettings.Platform == "ARM32", MosaSettings.Platform == "ARM64");
			}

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

		if (PhysicalEndpoint != null && unitTests.Any(test => test.ExpectsTermination && test.Status != UnitTestStatus.Skipped))
			throw new NotSupportedException("Expected-termination tests require an emulated serial transport.");

		WorkerCount = unitTests.Any(test => test.ExpectsTermination && test.Status != UnitTestStatus.Skipped)
			? 1
			: PhysicalEndpoint == null ? ResolveWorkerCount(MosaSettings.UnitTestWorkers, State.Total) : 1;
		StartWorkers();
	}

	public void WaitUntilComplete()
	{
		lock (Queue)
		{
			while (!Aborted && !Stopping && (Queue.Count != 0 || State.Workers.Any(worker => worker.Active.Count != 0
				|| worker.RetryQueue.Count != 0 || worker.ExpectedTerminationCompleted && !worker.TerminationDrained)))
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

			if (builder.IsSucccessful && PhysicalEndpoint != null)
			{
				if (!File.Exists(MosaSettings.ImageFile))
					throw new IOException("Physical unit-test disk image was not created.");
				OutputStatus($"Physical unit-test image ready: {MosaSettings.ImageFile}");
			}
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
		if (MosaSettings.Platform == "x86" || MosaSettings.Platform == "ARM32")
			BootMonitor = new QemuBootMonitor(MosaSettings.Platform == "x86");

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
			DebugServerEngine = new DebugServerEngine(MosaSettings.Platform is "x64" or "ARM32" or "ARM64",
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
			var endpoint = PhysicalEndpoint?.ToString() ?? (MosaSettings.EmulatorSerial == "pipe" ? MosaSettings.EmulatorSerialPipe : $"{MosaSettings.EmulatorSerialHost}:{MosaSettings.EmulatorSerialPort}");
			OutputStatus($"ERROR: Debug connection to {endpoint} failed: {connectionError}");
		}

		return false;
	}

	private void Connect()
	{
		DebugServerEngine.Stream = null;
		if (PhysicalEndpoint != null)
		{
			var client = new TcpClient(PhysicalEndpoint.AddressFamily);
			var connected = false;
			try
			{
				client.Connect(PhysicalEndpoint);
				client.NoDelay = true;
				DebugServerEngine.Stream = new DebugNetworkStream(client.Client, true);
				connected = true;
			}
			finally
			{
				if (!connected)
					client.Dispose();
			}
			return;
		}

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
		DebugServerEngine?.Disconnect();
		if (Process == null)
			return;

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
		"x64" or "ARM64" => Math.Max(connectionTimeout, 120000),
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

			if ((PhysicalEndpoint == null && (Process == null || Process.HasExited)) || !DebugServerEngine.IsConnected)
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

					if (PhysicalEndpoint == null && WorkerCount == 1)
						MosaSettings.EmulatorSerialPort++;
					KillVirtualMachine();
					if (PhysicalEndpoint != null)
						return false;
				}

				Thread.Sleep(Constant.ConnectionDelay);
			}

			return false;
		}
	}

	private bool StartEngineEx()
	{
		Ready = false;

		if (PhysicalEndpoint != null)
			OutputStatus($"Connecting to physical serial bridge at {PhysicalEndpoint}; start the target after staging the image.");
		else if (!LaunchVirtualMachine())
		{
			OutputStatus("ERROR: Unable to launch virtual machine");
			return false;
		}

		if (!ConnectToDebugEngine())
		{
			if (!Stopping)
				OutputStatus("ERROR: Unable to connect");
			return false;
		}

		if (!WaitForReady())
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

		WatchDog.Restart();
		return true;
	}

	private void CheckEngine()
	{
		var restart = false;
		var sendFailed = SendFailed;
		bool terminationCompleted;
		lock (Queue)
			terminationCompleted = ExpectedTerminationCompleted;

		lock (_lock)
		{
			if (Aborted)
				return;

			if (terminationCompleted)
			{
				lock (Queue)
				{
					if (Queue.Count == 0 && RetryQueue.Count == 0 && Active.Count == 0)
					{
						TerminationDrained = true;
						Monitor.PulseAll(Queue);
						return;
					}
				}
				restart = true;
			}
			else if (sendFailed)
			{
				SendFailed = false;
				restart = true;
			}
			else if (PhysicalEndpoint == null && Process == null)
			{
				OutputStatus("ERROR: Process not started");
				restart = true;
			}

			// Has VM exited? If yes, restart
			else if (PhysicalEndpoint == null && Process.HasExited)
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
					if (Active.Count != 0 && WatchDog.IsTimedOutAfter(ResolveActiveTimeout(MosaSettings.TimeOut, Active.Values)))
					{
						OutputStatus("ERROR: Timed out");
						if (MosaSettings.Diagnostic)
							OutputStatus($"Diagnostic: {Active.Count} outstanding tests; first: {UnitTestSerializer.FormatUnitTestResult(Active.Values.First())}. {DebugServerEngine.ReceiveDiagnostics}");
						restart = true;
					}
				}
				if (restart && MosaSettings.Diagnostic)
					BootMonitor?.Report(OutputStatus);
			}

			if (!restart)
				return;

			lock (Queue)
				terminationCompleted = ExpectedTerminationCompleted;
			KillVirtualMachine();
			if (PhysicalEndpoint != null)
			{
				OutputStatus("ERROR: Physical test run stopped; no automatic hardware restart was attempted.");
				lock (Queue)
				{
					Aborted = true;
					Monitor.PulseAll(Queue);
				}
				return;
			}
			lock (Queue)
			{
				terminationCompleted = ExpectedTerminationCompleted;
				if (!terminationCompleted)
					ConnectionErrors++;
				SendOneCount = 5;

				if (!terminationCompleted)
				{
					foreach (var test in Active.Values)
					{
						if (!test.ExpectsTermination)
						{
							if (Active.Count != 1)
							{
								RetryQueue.Enqueue(test);
								continue;
							}
						}

						test.Status = UnitTestStatus.FailedByCrash;
						OutputStatus($"ERROR: {UnitTestSerializer.FormatUnitTestResult(test)}");
						Errors++;
						State.Completed++;
					}
					Active.Clear();
					if (MosaSettings.UnitTestFailFast)
						CancelOutstanding();
				}

				CheckAbort();
				Monitor.PulseAll(Queue);
			}

			if (!Aborted && !Stopping)
			{
				OutputStatus("Re-starting engine...");
				if (WorkerCount == 1)
					MosaSettings.EmulatorSerialPort++;
				var started = StartEngine();
				lock (Queue)
				{
					if (terminationCompleted)
						ExpectedTerminationCompleted = false;
					Monitor.PulseAll(Queue);
				}
				if (!started && !Stopping)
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
				OutputStatus(PhysicalEndpoint == null ? "ERROR: No QEMU workers remain available; testing cannot continue." : "ERROR: Physical test target is unavailable; testing cannot continue.");
				Aborted = true;
			}
			else
			{
				OutputStatus($"WARNING: QEMU restart attempts exhausted; remaining tests will continue on available workers. Outstanding tests transferred to worker {replacement.WorkerNumber}.");
				foreach (var test in Active.Values)
				{
					if (test.ExpectsTermination)
					{
						test.Status = UnitTestStatus.FailedByCrash;
						Errors++;
						State.Completed++;
						continue;
					}
					replacement.RetryQueue.Enqueue(test);
				}
				Active.Clear();
				while (RetryQueue.Count != 0)
				{
					var test = RetryQueue.Dequeue();
					if (test.ExpectsTermination)
					{
						test.Status = UnitTestStatus.FailedByCrash;
						Errors++;
						State.Completed++;
					}
					else
						replacement.RetryQueue.Enqueue(test);
				}
			}
			Monitor.PulseAll(Queue);
		}
	}

	private static int ResolveActiveTimeout(int defaultTimeout, IEnumerable<UnitTest> activeTests)
	{
		var timeout = defaultTimeout;
		foreach (var test in activeTests)
			timeout = Math.Max(timeout, test.UnitTestAttribute?.TimeoutMilliseconds ?? 0);
		return timeout;
	}

	private void MessageCallBack(Stream source, int id, ulong data)
	{
		var connectionGeneration = DebugServerEngine.ConnectionGeneration;
		if (id == 0)
		{
			lock (Queue)
			{
				if (source == DebugServerEngine.Stream && connectionGeneration == DebugServerEngine.ConnectionGeneration)
					Ready = true;
			}
			return;
		}

		lock (Queue)
		{
			if (source != DebugServerEngine.Stream || connectionGeneration != DebugServerEngine.ConnectionGeneration || Aborted || Stopping || Unavailable)
				return;

			// Fail-fast cancels the rest of the batch, whose responses can still arrive.
			if (MosaSettings.UnitTestFailFast && Errors != 0)
				return;

			if (!Active.TryGetValue(id, out var unittest))
			{
				OutputStatus($"ERROR: Unexpected unit test response ID {id} (0x{id:X8}); restarting the connection. {DebugServerEngine.ReceiveDiagnostics}");
				DebugServerEngine.Disconnect();
				Monitor.PulseAll(Queue);
				return;
			}

			WatchDog.Restart();

			unittest.SerializedResult = data;

			if (unittest.ExpectsTermination)
			{
				CompleteExpectedTermination(unittest, data);
				Monitor.PulseAll(Queue);
				return;
			}

			Active.Remove(id);

			State.Completed++;

			if (MosaSettings.Diagnostic)
			{
				var elapsedSeconds = (int)State.Stopwatch.Elapsed.TotalSeconds;

				if (elapsedSeconds >= 1 && elapsedSeconds > State.LastProgressSecond)
				{
					State.LastProgressSecond = elapsedSeconds;
					var percentage = State.Completed * 100.0 / State.Total;
					var rate = State.Completed / State.Stopwatch.Elapsed.TotalSeconds;

					RunOutputStatus($"[Unit Tests] Count: {State.Completed} ({percentage:F1}%) | Elapsed: {elapsedSeconds} secs ({rate:F1}/s)");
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

	private void CompleteExpectedTermination(UnitTest unittest, ulong data)
	{
		var expected = Mosa.UnitTests.TerminationTrace.ResponseMagic | Mosa.UnitTests.TerminationTrace.TypeMask | unittest.ExpectedTerminationTrace;
		Active.Remove(unittest.UnitTestID);
		State.Completed++;

		ExpectedTerminationCompleted = true;
		if (data == expected)
		{
			unittest.Status = UnitTestStatus.Passed;
		}
		else
		{
			unittest.Status = UnitTestStatus.Failed;
			Errors++;
			OutputStatus($"ERROR: Expected pre-termination response 0x{expected:X16}, received 0x{data:X16}: {unittest.FullMethodName}");
			if (MosaSettings.UnitTestFailFast)
				CancelOutstanding();
			CheckAbort();
		}

		DebugServerEngine.Disconnect();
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
		}

		BootMonitor?.Dispose();
		BootMonitor = null;
	}
}
