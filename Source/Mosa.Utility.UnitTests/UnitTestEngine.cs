// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.IO.Pipes;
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

	private readonly OutputStatusDelegate OutputStatus;
	private readonly Func<CompilerHooks> CompilerHooksFactory;

	private MosaSettings MosaSettings = new();

	private readonly object _lock = new();

	private volatile bool Aborted;
	private volatile bool Stopping;
	private volatile bool Ready;
	private volatile int Errors;
	private volatile int ConnectionErrors;

	private volatile int SendOneCount = 0;

	private readonly Queue<UnitTest> Queue = new();
	private readonly Dictionary<int, UnitTest> Active = new();

	private Thread ProcessThread;

	private readonly Stopwatch Stopwatch = new();
	private WatchDog WatchDog;

	private int CompletedUnitTestCount;
	private int TotalUnitTestCount;
	private int LastProgressSecond = -1;

	#endregion Private Data Members

	public UnitTestEngine(MosaSettings mosaSettings, OutputStatusDelegate outputStatus, Func<CompilerHooks> compilerHooksFactory = null)
	{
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

		if (MosaSettings.Platform == "x64")
			OutputStatus("WARNING: The x64 test runner is experimental; runtime initialization, allocation, and exception handling are incomplete.");
		else if (MosaSettings.Platform == "ARM32")
			OutputStatus("WARNING: The ARM32 test runner is experimental; runtime and exception support are incomplete.");

		Initialize();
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

		if (Aborted)
			return;

		ProcessThread = new Thread(ProcessQueueLaunch)
		{
			Name = "ProcessQueue",
			IsBackground = true
		};

		ProcessThread.Start();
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
		Aborted = !StartEngine() && !Stopping;

		while (!Aborted && !Stopping)
		{
			lock (Queue)
			{
				if (Queue.Count == 0 && Active.Count == 0)
				{
					WatchDog.Restart();
				}

				if (Queue.Count > 0 || Active.Count > 0)
				{
					CheckEngine();
				}

				if (Aborted || Stopping)
					return;

				var count = Math.Min(Constant.MaxSendBatch, Queue.Count);
				count = Math.Min(count, Constant.MaxSentQueue - Active.Count);

				if (MosaSettings.Platform == "ARM32" && Active.Count != 0)
					count = 0;
				else if (MosaSettings.Platform != "ARM32" && count < Constant.MinSendBatch && SendOneCount == 0 && Queue.Count > Constant.MinSendBatch)
					count = 0;

				if (count > 0 && SendOneCount > 0)
					count = Active.Count == 0 ? 1 : 0;

				Send(count);

				if (count == 1 && SendOneCount > 0)
					SendOneCount--;

				if (MosaSettings.Platform == "ARM32" && !Aborted && !Stopping)
					Monitor.Wait(Queue, 100);
			}

			if (MosaSettings.Platform != "ARM32")
				Thread.Sleep(100);
		}
	}

	private void Send(int count)
	{
		if (count <= 0)
			return;

		//OutputStatus($"Batch: {count}");

		var messages = new List<UnitTest>(count);

		for (int i = 0; i < count; ++i)
		{
			var message = Queue.Dequeue();

			Active.Add(message.UnitTestID, message);

			messages.Add(message);
		}

		DebugServerEngine.Send(messages);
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
			CompletedUnitTestCount = 0;
			TotalUnitTestCount = 0;
			LastProgressSecond = -1;

			foreach (var unitTest in unitTests)
			{
				if (unitTest.Status == UnitTestStatus.Skipped)
					continue;

				Queue.Enqueue(unitTest);
				TotalUnitTestCount++;
			}

			if (MosaSettings.Platform == "ARM32")
				Monitor.Pulse(Queue);
		}
	}

	public void WaitUntilComplete()
	{
		while (true)
		{
			if (Aborted || Stopping)
				return;

			lock (Queue)
			{
				if (Queue.Count == 0 && Active.Count == 0)
					return;
			}

			Thread.Yield();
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

		if (Starter == null)
		{
			var compilerHook = CreateCompilerHook();

			Starter = new Starter(MosaSettings, compilerHook)
			{
				CaptureStandardError = true,
				ConfigureProcessStartInfo = QemuSupervisor.Configure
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
			DebugServerEngine = new DebugServerEngine(MosaSettings.Platform == "x64" || MosaSettings.Platform == "ARM32");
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

		if (connectionError != null)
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

	private bool WaitForReady()
	{
		var timeout = MosaSettings.Platform == "x64" ? Math.Max(MosaSettings.ConnectionTimeOut, 120000) : MosaSettings.ConnectionTimeOut;
		var watchdog = new WatchDog(timeout);

		while (!Stopping && !watchdog.IsTimedOut)
		{
			if (Ready)
			{
				WatchDog.Restart();
				return true;
			}

			Thread.Yield();
		}

		return false;
	}

	public bool StartEngine()
	{
		lock (_lock)
		{
			for (var attempt = 0; !Aborted && !Stopping && attempt < MosaSettings.MaxAttempts; attempt++)
			{
				OutputStatus("Starting Engine...");

				if (StartEngineEx())
				{
					return true;
				}
				else
				{
					OutputStatus("ERROR: Engine start failed!");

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
			OutputStatus("Virtual machine launched");
		}
		else
		{
			OutputStatus("ERROR: Unable to launch virtual machine");
			return false;
		}

		if (ConnectToDebugEngine())
		{
			OutputStatus("Engine connected!");
		}
		else
		{
			OutputStatus("ERROR: Unable to connect");
			return false;
		}

		if (WaitForReady())
		{
			OutputStatus("Engine ready!");
			WatchDog.Restart();
		}
		else
		{
			OutputStatus("ERROR: No ready signal received");
			return false;
		}

		return true;
	}

	private void CheckEngine()
	{
		var restart = false;

		lock (_lock)
		{
			if (Aborted)
				return;

			// Has the process not started? If yes, start
			if (Process == null)
			{
				OutputStatus("ERROR: Proces not started");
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

			// Has process stop responding more than X milliseconds; if yes, restart
			else if (WatchDog.IsTimedOut)
			{
				OutputStatus("ERROR: Timed out");
				restart = true;
			}

			if (restart)
			{
				KillVirtualMachine();

				ConnectionErrors++;
				CheckAbort();

				SendOneCount = 5;

				if (Active.Count == 1)
				{
					foreach (var entry in Active)
					{
						entry.Value.Status = UnitTestStatus.FailedByCrash;
						OutputStatus($"ERROR: {UnitTestSerializer.FormatUnitTestResult(entry.Value)}");
						Errors++;
					}

					if (MosaSettings.UnitTestFailFast)
						Queue.Clear();
					CheckAbort();
				}
				else
				{
					foreach (var test in Active)
					{
						Queue.Enqueue(test.Value);
					}
				}

				Active.Clear();

				if (!Aborted && Queue.Count != 0)
				{
					OutputStatus("Re-starting engine...");

					MosaSettings.EmulatorSerialPort++;

					if (!StartEngine())
					{
						KillVirtualMachine();
						Aborted = true;
					}
				}
			}
		}

		return;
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
			if (source != DebugServerEngine.Stream)
				return;

			// Fail-fast cancels the rest of the batch, whose responses can still arrive.
			if (MosaSettings.UnitTestFailFast && Errors != 0)
				return;

			WatchDog.Restart();

			var unittest = Active[id];
			unittest.SerializedResult = data;

			Active.Remove(id);

			CompletedUnitTestCount++;

			if ((MosaSettings.Diagnostic || MosaSettings.Platform == "ARM32") && Stopwatch.Elapsed.TotalSeconds >= 1)
			{
				var elapsedSeconds = (int)Stopwatch.Elapsed.TotalSeconds;
				var interval = MosaSettings.Diagnostic ? 1 : 10;

				if (elapsedSeconds >= interval && (LastProgressSecond < 0 || elapsedSeconds - LastProgressSecond >= interval))
				{
					LastProgressSecond = elapsedSeconds;

					var percentage = TotalUnitTestCount > 0 ? (CompletedUnitTestCount * 100.0) / TotalUnitTestCount : 0;
					var rate = CompletedUnitTestCount / Stopwatch.Elapsed.TotalSeconds;

					OutputStatus($"[Unit Tests] Count: {CompletedUnitTestCount} ({percentage:F1}%) | Elapsed: {elapsedSeconds} secs ({rate:F1}/s)");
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
				{
					Queue.Clear();
					foreach (var active in Active.Values)
					{
						active.Status = UnitTestStatus.Skipped;
					}
					Active.Clear();
				}

				CheckAbort();
			}

			if (MosaSettings.Platform == "ARM32")
				Monitor.Pulse(Queue);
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

		if (ProcessThread != null && Thread.CurrentThread != ProcessThread)
			ProcessThread.Join();
	}
}
