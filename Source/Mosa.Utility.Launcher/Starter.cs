// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Mosa.Compiler.Common;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Utility.Configuration;

namespace Mosa.Utility.Launcher;

public class Starter : BaseLauncher
{
	public MosaLinker Linker { get; }

	public bool IsSuccessful { get; private set; }

	public Process Process { get; private set; }

	public bool CaptureStandardError { get; set; }

	public Action<ProcessStartInfo> ConfigureProcessStartInfo { get; set; }

	private (int Width, int Height)? hostScreenSize;
	private bool positionQemuWindow;

	private enum TestMonitorResult
	{
		Passed,
		Failed,
		ConnectionTimeout
	}

	private readonly object lockObject = new object();
	private List<string> serialCaptureErrors;

	public bool SerialLogCaptured { get; private set; }

	public Starter(MosaSettings mosaSettings, CompilerHooks compilerHooks)
		: base(mosaSettings, compilerHooks) { }

	public Starter(MosaSettings mosaSettings, CompilerHooks compilerHooks, MosaLinker linker)
		: base(mosaSettings, compilerHooks) => Linker = linker;

	public bool Launch(bool waitForExit = false)
	{
		IsSuccessful = false;
		Process = null;
		SerialLogCaptured = false;
		serialCaptureErrors = null;

		try
		{
			var captureSerialLog = !string.IsNullOrWhiteSpace(MosaSettings.SerialDebugLog);

			if (MosaSettings.LauncherTest && !captureSerialLog)
				return LaunchTestWithRetry();

			if (captureSerialLog)
				return LaunchWithSerialLog();

			Process = LaunchVM();

			if (Process == null)
				return false;

			ConfigureProcessStartInfo?.Invoke(Process.StartInfo);

			if (MosaSettings.LauncherSerial)
			{
				IsSuccessful = StartSerialMonitor(Process);
				return IsSuccessful;
			}

			ConfigureStandardError(Process);
			Process.Start();
			if (CaptureStandardError)
				Process.BeginErrorReadLine();

			PositionQemuWindow(Process);

			if (MosaSettings.LaunchDebugger)
				LaunchDebugger();
			else if (MosaSettings.LaunchGDB)
				LaunchGDB();

			IsSuccessful = true;
		}
		catch (Exception e)
		{
			IsSuccessful = false;
			Process = null;
			OutputStatus($"Exception: {e}");
		}
		finally
		{
			// Fix for Linux
			if (waitForExit && Process != null)
				Process.WaitForExit();
		}

		return IsSuccessful;
	}

	private bool LaunchWithSerialLog()
	{
		var attempts = Math.Max(1, MosaSettings.MaxAttempts);
		var connectionTimeout = Math.Max(1, MosaSettings.ConnectionTimeOut);

		for (var attempt = 0; attempt < attempts; attempt++)
		{
			Process = LaunchVM();
			if (Process == null)
				return false;

			ConfigureProcessStartInfo?.Invoke(Process.StartInfo);
			var diagnostics = StartProcess(Process);
			PositionQemuWindow(Process);

			serialCaptureErrors = CaptureSerialLog(Process, MosaSettings.EmulatorSerialHost, MosaSettings.EmulatorSerialPort,
				connectionTimeout, MosaSettings.EmulatorMaxRuntime, MosaSettings.SerialDebugLog, OutputStatus, diagnostics, out var listenerOpened);

			SerialLogCaptured = true;
			IsSuccessful = serialCaptureErrors.Count == 0;

			foreach (var error in serialCaptureErrors)
				OutputStatus(error);

			if (!ShouldRetrySerialStartup(IsSuccessful, listenerOpened))
				break;

			if (attempt + 1 < attempts)
			{
				Process.Dispose();
				Process = null;
				MosaSettings.EmulatorSerialPort = NextSerialPort(MosaSettings.EmulatorSerialPort);
				OutputStatus($"QEMU did not open its serial listener; retrying with a new port ({attempt + 2}/{attempts}).");
			}
		}

		if (IsSuccessful && MosaSettings.LauncherTest && string.IsNullOrWhiteSpace(MosaSettings.SerialValidateRules))
		{
			IsSuccessful = File.ReadAllText(MosaSettings.SerialDebugLog).Contains("##PASS##", StringComparison.Ordinal);
			OutputStatus(IsSuccessful ? "Test Result: PASSED" : "Test Result: FAILED");
		}

		return IsSuccessful;
	}

	internal static bool ShouldRetrySerialStartup(bool successful, bool listenerOpened) => !successful && !listenerOpened;

	private List<string> StartProcess(Process process)
	{
		var diagnostics = new List<string>();
		process.StartInfo.RedirectStandardError = true;
		process.StartInfo.RedirectStandardOutput = true;
		process.ErrorDataReceived += (_, args) => CaptureDiagnostic(diagnostics, "QEMU stderr", args.Data);
		process.OutputDataReceived += (_, args) => CaptureDiagnostic(diagnostics, "QEMU stdout", args.Data);

		ConfigureStandardError(process);
		process.Start();
		process.BeginErrorReadLine();
		process.BeginOutputReadLine();

		return diagnostics;
	}

	private void ConfigureStandardError(Process process)
	{
		if (!CaptureStandardError)
			return;

		process.StartInfo.RedirectStandardError = true;
		process.ErrorDataReceived += (_, args) =>
		{
			if (!string.IsNullOrEmpty(args.Data))
				OutputStatus($"VM: {args.Data}");
		};
	}

	private static void CaptureDiagnostic(List<string> diagnostics, string source, string data)
	{
		if (string.IsNullOrEmpty(data))
			return;

		lock (diagnostics)
			diagnostics.Add($"{source}: {data}");
	}

	public bool ValidateSerialLog()
	{
		if (!SerialLogCaptured)
			throw new InvalidOperationException("A serial debug log must be captured before validation.");

		var logPath = MosaSettings.SerialDebugLog;
		SerialLogValidation validation;

		try
		{
			validation = SerialLogValidation.Parse(File.ReadAllText(MosaSettings.SerialValidateRules));
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
		{
			var message = $"Validation setup failed: {exception.Message}";

			OutputStatus(message);
			File.WriteAllText(logPath + ".validation.txt", string.Join(Environment.NewLine, serialCaptureErrors.Append(message)) + Environment.NewLine);

			return false;
		}

		return validation.ValidateFile(logPath, OutputStatus, serialCaptureErrors);
	}

	private const string ConnectionTimeoutError = "Serial connection timed out before QEMU opened its listener.";

	private static List<string> CaptureSerialLog(Process process, string host, ushort port, int connectionTimeoutMilliseconds,
		int timeoutSeconds, string logPath, Action<string> output, List<string> diagnostics, out bool listenerOpened)
	{
		var serial = new StringBuilder();
		var errors = new List<string>();
		listenerOpened = false;

		try
		{
			if (timeoutSeconds <= 0)
				throw new ArgumentOutOfRangeException(nameof(timeoutSeconds), "Serial capture timeout must be positive.");
			if (connectionTimeoutMilliseconds <= 0)
				throw new ArgumentOutOfRangeException(nameof(connectionTimeoutMilliseconds), "Serial connection timeout must be positive.");

			using var client = new SimpleTCP();
			client.OnStatusUpdate = status => output(status);

			listenerOpened = ConnectWhenReady(process, client, host, port, connectionTimeoutMilliseconds, output, errors);
			if (listenerOpened)
				CaptureSerial(process, client, timeoutSeconds, serial, errors);
		}
		catch (IOException exception)
		{
			errors.Add($"Serial capture failed: {exception.Message}");
		}
		catch (System.Net.Sockets.SocketException exception)
		{
			errors.Add($"Serial capture failed: {exception.Message}");
		}
		finally
		{
			var terminatedByLauncher = false;
			try
			{
				if (!process.HasExited)
				{
					process.Kill(true);
					terminatedByLauncher = true;
				}
			}
			catch (InvalidOperationException) when (process.HasExited)
			{
			}

			process.WaitForExit();
			CaptureProcessDiagnostics(process, diagnostics, output, terminatedByLauncher);
		}

		File.WriteAllText(logPath, serial.ToString());
		output($"Serial debug log: {logPath}");

		return errors;
	}

	private static bool ConnectWhenReady(Process process, SimpleTCP client, string host, ushort port, int timeoutMilliseconds,
		Action<string> output, List<string> errors)
	{
		var timer = Stopwatch.StartNew();

		while (timer.ElapsedMilliseconds < timeoutMilliseconds)
		{
			if (process.HasExited)
			{
				client.Disconnect();
				errors.Add($"QEMU exited with code {process.ExitCode} before opening its serial listener.");
				return false;
			}

			if (client.Connect(host, port))
				return true;

			client.Disconnect();
			Thread.Sleep(100);
		}

		client.Disconnect();
		output("Timeout!");
		errors.Add(ConnectionTimeoutError);
		return false;
	}

	private static void CaptureProcessDiagnostics(Process process, List<string> diagnostics, Action<string> output,
		bool terminatedByLauncher)
	{
		if (diagnostics == null)
			return;

		output(terminatedByLauncher
			? $"QEMU terminated by launcher after serial capture (exit code {process.ExitCode})."
			: $"QEMU exited before launcher termination (exit code {process.ExitCode}).");

		lock (diagnostics)
		{
			foreach (var diagnostic in diagnostics)
				output(diagnostic);
		}
	}

	internal static ushort NextSerialPort(ushort port)
	{
		var next = port + 1;
		if (next < MosaSettings.Constant.SerialPortMinimum || next >= MosaSettings.Constant.SerialPortMaximumExclusive)
			next = MosaSettings.Constant.SerialPortMinimum;

		return (ushort)next;
	}

	private static void CaptureSerial(Process process, SimpleTCP client, int timeoutSeconds, StringBuilder serial, List<string> errors)
	{
		var timer = Stopwatch.StartNew();
		var quiet = Stopwatch.StartNew();
		var buffer = new byte[4096];
		var chars = new char[Encoding.UTF8.GetMaxCharCount(buffer.Length)];
		var decoder = Encoding.UTF8.GetDecoder();
		var markerSeen = false;
		var completed = false;

		while (timer.Elapsed < TimeSpan.FromSeconds(timeoutSeconds))
		{
			var bytes = client.GetBytes();

			if (bytes.Length > 0)
			{
				var offset = 0;

				while (offset < bytes.Length)
				{
					var count = Math.Min(buffer.Length, bytes.Length - offset);

					serial.Append(chars, 0, decoder.GetChars(bytes, offset, count, chars, 0));
					offset += count;
				}

				quiet.Restart();

				var text = serial.ToString();

				markerSeen = text.Contains("##PASS##", StringComparison.Ordinal) || text.Contains("##KILL##", StringComparison.Ordinal);
			}
			else if (!client.IsConnected)
			{
				if (client.ReceiveError != null)
					errors.Add($"Serial capture failed: {client.ReceiveError.Message}");
				else if (process.WaitForExit(1000))
				{
					completed = process.ExitCode == 0;

					if (!completed)
						errors.Add($"VM exited with code {process.ExitCode}.");
				}
				else
					errors.Add("Serial connection closed before the VM completed.");

				break;
			}

			Thread.Sleep(10);

			if (markerSeen && quiet.Elapsed >= TimeSpan.FromMilliseconds(500))
			{
				completed = true;
				break;
			}
		}

		serial.Append(chars, 0, decoder.GetChars(Array.Empty<byte>(), 0, 0, chars, 0, true));

		if (!completed && errors.Count == 0)
			errors.Add("Serial capture timed out before the run completed.");
	}

	private bool LaunchTestWithRetry()
	{
		for (var attempt = 0; attempt < MosaSettings.MaxAttempts; attempt++)
		{
			Process = LaunchVM();
			if (Process == null)
				return false;

			var result = StartTestMonitor(Process, "##PASS##");

			if (result != TestMonitorResult.ConnectionTimeout)
			{
				IsSuccessful = result == TestMonitorResult.Passed;
				return IsSuccessful;
			}

			if (attempt + 1 == MosaSettings.MaxAttempts)
				break;

			MosaSettings.EmulatorSerialPort++;
			OutputStatus($"ERROR: Serial connection timed out; restarting VM ({attempt + 2}/{MosaSettings.MaxAttempts}).");
		}

		IsSuccessful = false;
		return false;
	}

	private TestMonitorResult StartTestMonitor(Process process, string successText)
	{
		var success = false;
		var kill = false;

		var client = new SimpleTCP();
		var watchDog = new WatchDog(MosaSettings.EmulatorMaxRuntime * 1000);

		client.OnStatusUpdate = OutputStatus;
		client.OnDataAvailable = () =>
		{
			while (client.HasLine)
			{
				var line = client.GetLine();

				OutputSerialLine(line);

				if (line.Contains(successText))
					success = true;

				if (line == "##KILL##")
					kill = true;

				watchDog.Restart();
			}
		};

		try
		{
			process.Start();

			OutputStatus("VM Output");
			OutputStatus("========================");

			if (!client.Connect(MosaSettings.EmulatorSerialHost, MosaSettings.EmulatorSerialPort, 10000))
				return TestMonitorResult.ConnectionTimeout;

			watchDog.Restart();

			while (!(success || watchDog.IsTimedOut || kill))
			{
				if (!client.IsConnected)
					return TestMonitorResult.Failed;

				Thread.Yield();
			}
		}
		finally
		{
			client.Disconnect();

			try
			{
				if (!process.HasExited)
					process.Kill(true);
			}
			catch (InvalidOperationException) when (process.HasExited)
			{
			}

			process.WaitForExit();
		}

		OutputStatus("========================");
		if (kill)
			OutputStatus("Kill command received");

		OutputStatus($"VM Exit Code: {process.ExitCode}");
		OutputStatus(success ? "Test Result: PASSED" : "Test Result: FAILED");

		if (MosaSettings.LauncherExit)
			Environment.Exit(success ? 0 : 1);

		return success ? TestMonitorResult.Passed : TestMonitorResult.Failed;
	}

	private void OutputSerialLine(string line)
	{
		if (!MosaSettings.LauncherSerialMarkersOnly || line.Contains("##"))
		{
			lock (lockObject)
				OutputStatus(line);
		}
	}

	private bool StartSerialMonitor(Process process)
	{
		var success = false;
		var kill = false;

		var client = new SimpleTCP();
		var watchDog = new WatchDog(MosaSettings.EmulatorMaxRuntime * 1000);

		client.OnStatusUpdate = OutputStatus;
		client.OnDataAvailable = () =>
		{
			while (client.HasLine)
			{
				var line = client.GetLine();

				OutputSerialLine(line);

				if (line == "##KILL##")
					kill = true;

				watchDog.Restart();
			}
		};

		try
		{
			process.Start();
			PositionQemuWindow(process);

			OutputStatus("VM Output");
			OutputStatus("========================");

			if (!client.Connect(MosaSettings.EmulatorSerialHost, MosaSettings.EmulatorSerialPort, 10000))
				return false;

			watchDog.Restart();

			while (!(success || watchDog.IsTimedOut || kill))
			{
				if (!client.IsConnected)
					return false;

				Thread.Yield();
			}
		}
		finally
		{
			client.Disconnect();
			process.Kill(true);
			process.WaitForExit();
		}

		OutputStatus("========================");

		if (kill)
			OutputStatus("Kill command received");

		OutputStatus($"VM Exit Code: {process.ExitCode}");

		if (MosaSettings.LauncherExit)
			Environment.Exit(0);

		return success;
	}

	public Process LaunchVM()
	{
		hostScreenSize = null;
		positionQemuWindow = false;
		if (MosaSettings.Platform.Equals("RISCV64", StringComparison.OrdinalIgnoreCase) && !MosaSettings.Emulator.Equals("qemu", StringComparison.OrdinalIgnoreCase))
			throw new NotSupportedException("RISC-V Nova currently supports only QEMU.");
		if ((MosaSettings.EmulatorHostScreen || MosaSettings.EmulatorFullScreen) && MosaSettings.Emulator != "qemu")
			throw new InvalidOperationException("-host-screen and -fullscreen are supported only with QEMU.");

		if (!IsNetworkConfigurationSupported())
		{
			OutputStatus($"ERROR: Network adapter '{MosaSettings.EmulatorNetwork}' is not supported by {MosaSettings.Emulator} on {MosaSettings.Platform}.");
			IsSuccessful = false;
			return null;
		}

		return MosaSettings.Emulator switch
		{
			"qemu" => LaunchQemu(),
			"bochs" => LaunchBochs(),
			"vmware" => LaunchVMware(),
			"virtualbox" => LaunchVirtualBox(),
			_ => throw new InvalidOperationCompilerException()
		};
	}

	private bool IsNetworkConfigurationSupported()
	{
		var network = MosaSettings.EmulatorNetwork.ToLowerInvariant();
		if (network == "none")
			return true;

		if (MosaSettings.Platform.Equals("RISCV64", StringComparison.OrdinalIgnoreCase))
			return MosaSettings.Emulator.Equals("qemu", StringComparison.OrdinalIgnoreCase) && network == "virtio-net-mmio";
		if (MosaSettings.Platform.Equals("ARM32", StringComparison.OrdinalIgnoreCase)
			|| MosaSettings.Platform.Equals("ARM64", StringComparison.OrdinalIgnoreCase))
			return false;

		return MosaSettings.Emulator.ToLowerInvariant() switch
		{
			"qemu" => network is "e1000" or "e1000-82545em" or "e1000e" or "virtio-net" or "virtio-net-mmio" or "vmxnet3",
			"vmware" => network is "e1000" or "e1000-82545em" or "e1000e" or "vmxnet3",
			"virtualbox" => network is "e1000" or "e1000-82545em" or "virtio-net",
			_ => false
		};
	}

	internal static (int Width, int Height) GetQemuHostScreenSize(int width, int height, bool fullScreen)
	{
		return fullScreen ? (width, height) : ((int)((long)width * 80 / 100), (int)((long)height * 80 / 100));
	}

	internal static string GetQemuCpuModel(string generation, bool acceleration, bool is64Bit)
	{
		var model = generation switch
		{
			"Core2" or "Base" => "core2duo",
			"SandyBridge" => "SandyBridge",
			"Haswell" or "Modern" => "Haswell",
			_ => throw new ArgumentException($"Invalid CPU generation '{generation}'. Accepted values: Core2, SandyBridge, Haswell, Base, Modern.")
		};

		if (!acceleration)
			model += ",-pcid,-tsc-deadline,-hle,-invpcid,-rtm";
		if (!is64Bit)
			model += ",-lm";

		return model;
	}

	public void PositionQemuWindow(Process process)
	{
		if (!positionQemuWindow || !hostScreenSize.HasValue)
			return;

		try
		{
			WindowsHostDisplay.PositionWindow(process, hostScreenSize.Value.Width, hostScreenSize.Value.Height);
		}
		catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception)
		{
			OutputStatus($"WARNING: Unable to position the QEMU window on the primary display: {ex.Message}");
		}
	}

	private Process LaunchQemu()
	{
		// OutputStatus("Launching QEMU");

		if (MosaSettings.Platform.Equals("RISCV64", StringComparison.OrdinalIgnoreCase))
			return LaunchRISCV64Qemu();

		var microvm = QemuMicrovmSettings.IsMicrovm(MosaSettings);
		QemuMicrovmSettings.Validate(MosaSettings);
		if (!string.IsNullOrEmpty(MosaSettings.EmulatorMachine) && !microvm)
			throw new NotSupportedException("Unsupported QEMU machine: " + MosaSettings.EmulatorMachine);

		var guiMode = (MosaSettings.OSBootOptions ?? string.Empty).Split(',').Any(option => option == "ui=gui");
		var fullScreen = MosaSettings.EmulatorFullScreen && guiMode;
		hostScreenSize = null;
		if (MosaSettings.EmulatorHostScreen)
		{
			if (!OperatingSystem.IsWindows())
				throw new PlatformNotSupportedException("-host-screen currently requires Windows.");
			if (!MosaSettings.EmulatorDisplay || MosaSettings.LauncherTest || MosaSettings.EmulatorGraphics != "virtio")
				throw new InvalidOperationException("-host-screen requires a graphical QEMU VirtIO display.");
			var screenSize = WindowsHostDisplay.GetScreenSize(fullScreen);
			hostScreenSize = GetQemuHostScreenSize(screenSize.Width, screenSize.Height, fullScreen);
			positionQemuWindow = !fullScreen;
			OutputStatus($"QEMU primary display {(fullScreen ? "size" : "work area")}: {screenSize.Width}x{screenSize.Height}; initial VirtIO size: {hostScreenSize.Value.Width}x{hostScreenSize.Value.Height}.");
		}

		string qemuApp, qemuUefi;

		var sb = new StringBuilder();

		sb.Append(QemuMicrovmSettings.GetMachineArguments(MosaSettings));

		if (MosaSettings.EmulatorAcceleration)
		{
			if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
				sb.Append("-accel whpx ");
			else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
				sb.Append("-accel hvf ");
			else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
				sb.Append("-accel kvm ");
			else
				throw new NotSupportedException("Requested unsupported QEMU acceleration for host platform.");
		}
		else if (string.Equals(MosaSettings.Platform, "ARM64", StringComparison.OrdinalIgnoreCase))
		{
			sb.Append("-accel tcg,tb-size=64 ");
		}

		sb.Append("-m ");
		sb.Append(MosaSettings.EmulatorMemory);
		sb.Append('M');

		sb.Append(" -smp cores=");
		sb.Append(MosaSettings.EmulatorCores);

		switch (MosaSettings.Platform.ToLowerInvariant())
		{
			case "x86":
				{
					qemuApp = MosaSettings.QemuX86App;
					qemuUefi = MosaSettings.QemuEdk2X86;
					sb.Append(" -cpu ");
					sb.Append(GetQemuCpuModel(MosaSettings.CpuGeneration, MosaSettings.EmulatorAcceleration, false));
					break;
				}
			case "x64":
				{
					qemuApp = MosaSettings.QemuX64App;
					qemuUefi = MosaSettings.QemuEdk2X64;
					sb.Append(" -cpu ");
					sb.Append(GetQemuCpuModel(MosaSettings.CpuGeneration, MosaSettings.EmulatorAcceleration, true));
					if (MosaSettings.EmulatorCores > 1)
						sb.Append(",vendor=GenuineIntel");
					break;
				}
			case "arm32":
				{
					qemuApp = MosaSettings.QemuARM32App;
					qemuUefi = MosaSettings.QemuEdk2ARM32;
					sb.Append(" -M raspi2b -cpu cortex-a7");
					break;
				}
			case "arm64":
				{
					qemuApp = MosaSettings.QemuARM64App;
					qemuUefi = MosaSettings.QemuEdk2ARM64;
					sb.Append(" -M virt,gic-version=3 -cpu cortex-a57");
					break;
				}
			default: throw new CompilerException($"Unknown platform: {MosaSettings.Platform}");
		}

		if (!MosaSettings.Platform.Equals("ARM64", StringComparison.OrdinalIgnoreCase)
			&& MosaSettings.EmulatorNetwork.Equals("e1000e", StringComparison.OrdinalIgnoreCase))
			sb.Append(" -machine q35");

		if (MosaSettings.ImageFirmware == "uefi" && (string.IsNullOrWhiteSpace(qemuUefi) || !File.Exists(qemuUefi)))
		{
			OutputStatus($"ERROR: QEMU UEFI firmware for {MosaSettings.Platform} was not found. Configure AppLocation.QemuEDK2{MosaSettings.Platform.ToUpperInvariant()} with a valid firmware file.");
			IsSuccessful = false;
			return null;
		}

		if (string.Equals(MosaSettings.Platform, "ARM32", StringComparison.OrdinalIgnoreCase))
		{
			// The property getter defaults to std for x86. Normalization preserves
			// an unspecified value so it is not treated as an ARM32 device request.
			var graphics = MosaSettings.Settings.GetProperty(Name.Emulator_Graphics) != null ? MosaSettings.EmulatorGraphics : null;
			if (graphics is "virtio" or "vmware" or "cirrus" or "std" or "ramfb")
			{
				OutputStatus($"ERROR: QEMU raspi2b does not support the requested graphics device '{graphics}'.");
				IsSuccessful = false;
				return null;
			}
		}
		else if (string.Equals(MosaSettings.Platform, "ARM64", StringComparison.OrdinalIgnoreCase))
		{
			var graphics = MosaSettings.Settings.GetProperty(Name.Emulator_Graphics) != null ? MosaSettings.EmulatorGraphics : "none";
			if (graphics == "virtio")
			{
				OutputStatus("ERROR: QEMU ARM64 VirtIO VGA is not supported; use Emulator.Graphics=ramfb for a firmware framebuffer.");
				IsSuccessful = false;
				return null;
			}

			if (graphics == "ramfb")
				sb.Append(" -device ramfb");
			else if (graphics != "none")
			{
				OutputStatus($"ERROR: QEMU ARM64 does not support the requested graphics device '{graphics}'; use Emulator.Graphics=ramfb or none.");
				IsSuccessful = false;
				return null;
			}
		}
		else if (!microvm)
		{
			switch (MosaSettings.EmulatorGraphics)
			{
				case "virtio":
					sb.Append(" -device virtio-vga");
					if (hostScreenSize.HasValue)
						sb.Append($",xres={hostScreenSize.Value.Width},yres={hostScreenSize.Value.Height}");
					break;

				case "vmware": sb.Append(" -vga vmware"); break;
				case "cirrus": sb.Append(" -vga cirrus"); break;
				case "std": sb.Append(" -vga std"); break;
				case "ramfb": sb.Append(" -device ramfb"); break;
			}
		}

		if (!MosaSettings.EmulatorDisplay || MosaSettings.LauncherTest)
			sb.Append(" -display none");
		else
		{
			sb.Append(RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? " -display cocoa" : " -display sdl");
			if (fullScreen)
				sb.Append(" -full-screen");
			if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
				OutputStatus("QEMU: Ctrl+Alt+G releases the mouse; in full-screen, first press Ctrl+Alt+F.");
		}

		if (!MosaSettings.Platform.Equals("ARM32", StringComparison.OrdinalIgnoreCase)
			&& !MosaSettings.Platform.Equals("ARM64", StringComparison.OrdinalIgnoreCase))
		{
			switch (MosaSettings.EmulatorNetwork.ToLowerInvariant())
			{
				case "e1000": sb.Append(" -nic user,model=e1000"); break;
				case "e1000-82545em": sb.Append(" -nic user,model=e1000-82545em"); break;
				case "e1000e": sb.Append(" -nic user,model=e1000e"); break;
				case "virtio-net": sb.Append(" -netdev user,id=mosa-net -device virtio-net-pci,netdev=mosa-net,disable-legacy=on"); break;
				case "virtio-net-mmio": sb.Append(" -netdev user,id=mosa-net -device virtio-net-device,netdev=mosa-net"); break;
				case "vmxnet3": sb.Append(" -nic user,model=vmxnet3"); break;
			}
		}

		var serial = MosaSettings.EmulatorSerial;

		if (MosaSettings.LauncherSerial || MosaSettings.LauncherTest || !string.IsNullOrWhiteSpace(MosaSettings.SerialDebugLog))
			serial = "tcpserver";

		switch (serial)
		{
			case "pipe":
				{
					sb.Append(" -serial pipe:\"");
					sb.Append(MosaSettings.EmulatorSerialPipe);
					sb.Append('"');
					break;
				}
			case "tcpserver":
				{
					sb.Append(" -serial tcp:");
					sb.Append(MosaSettings.EmulatorSerialHost);
					sb.Append(':');
					sb.Append(MosaSettings.EmulatorSerialPort);
					sb.Append(!string.IsNullOrWhiteSpace(MosaSettings.SerialDebugLog) ? ",server,wait" : ",server,nowait");
					break;
				}
			case "tcpclient":
				{
					sb.Append(" -serial tcp:");
					sb.Append(MosaSettings.EmulatorSerialHost);
					sb.Append(':');
					sb.Append(MosaSettings.EmulatorSerialPort);
					break;
				}
			default:
				{
					sb.Append(" -serial null");
					break;
				}
		}

		if (MosaSettings.EmulatorGDB)
		{
			sb.Append(" -S -gdb tcp::");
			sb.Append(MosaSettings.GDBPort);
		}

		switch (MosaSettings.ImageFormat)
		{
			case "bin":
				{
					sb.Append(" -kernel \"");
					sb.Append(MosaSettings.ImageFile);
					sb.Append('"');
					var kernelCommandLine = QemuMicrovmSettings.GetKernelCommandLine(MosaSettings, MosaSettings.EmulatorKernelCommandLine);
					if (!string.IsNullOrEmpty(kernelCommandLine))
					{
						if (kernelCommandLine.IndexOfAny(new[] { '"', '\r', '\n' }) >= 0)
							throw new ArgumentException("Kernel command line contains an unsupported quote or newline");
						sb.Append(" -append \"");
						sb.Append(kernelCommandLine);
						sb.Append('"');
					}
					break;
				}
			default:
				{
					var arm64 = string.Equals(MosaSettings.Platform, "ARM64", StringComparison.OrdinalIgnoreCase);
					sb.Append(arm64 ? " -drive if=none,id=mosa-disk,format=raw,file=\"" : " -drive format=raw,file=\"");
					sb.Append(MosaSettings.ImageFile);
					sb.Append('"');
					if (arm64)
						sb.Append(" -device virtio-blk-device,drive=mosa-disk");
					break;
				}
		}

		switch (MosaSettings.ImageFirmware)
		{
			case "bios":
				{
					sb.Append(" -L \"");
					sb.Append(MosaSettings.QemuBIOS);
					sb.Append('"');
					break;
				}
			case "uefi":
				{
					sb.Append(" -drive if=pflash,format=raw,readonly=on,file=\"");
					sb.Append(qemuUefi);
					sb.Append('"');
					break;
				}
		}

		return CreateApplicationProcess(qemuApp, sb.ToString());
	}

	private Process LaunchRISCV64Qemu()
	{
		if (MosaSettings.EmulatorMemory is not (128 or 256) || MosaSettings.EmulatorCores != 1)
			throw new NotSupportedException("RISC-V Nova supports only QEMU virt with 128 or 256 MiB RAM and one hart.");
		if (!MosaSettings.ImageFormat.Equals("bin", StringComparison.OrdinalIgnoreCase))
			throw new NotSupportedException("RISC-V Nova requires direct ELF kernel output (Image.Format=bin).");
		if (!MosaSettings.ImageFirmware.Equals("none", StringComparison.OrdinalIgnoreCase))
			throw new NotSupportedException("RISC-V Nova uses OpenSBI supplied by QEMU and does not accept x86 BIOS/UEFI firmware settings.");
		if (string.IsNullOrWhiteSpace(MosaSettings.QemuRISCV64App))
			throw new FileNotFoundException("qemu-system-riscv64 was not found. Configure AppLocation.QemuRISCV64.");
		if (!string.IsNullOrEmpty(MosaSettings.EmulatorMachine) && !MosaSettings.EmulatorMachine.Equals("virt", StringComparison.OrdinalIgnoreCase))
			throw new NotSupportedException("RISC-V Nova currently supports only the QEMU virt machine.");
		if (MosaSettings.EmulatorAcceleration)
			throw new NotSupportedException("RISC-V Nova currently supports QEMU TCG only.");
		var virtioNetwork = MosaSettings.EmulatorNetwork.Equals("virtio-net-mmio", StringComparison.OrdinalIgnoreCase);
		var virtioInput = MosaSettings.EmulatorInput.Equals("virtio", StringComparison.OrdinalIgnoreCase);
		var dataDisk = MosaSettings.EmulatorDataDisk;
		var hasDataDisk = !string.IsNullOrWhiteSpace(dataDisk);
		if (hasDataDisk && !File.Exists(dataDisk))
			throw new FileNotFoundException("RISC-V read-only data disk was not found", dataDisk);
		var deviceCount = (virtioNetwork ? 1 : 0) + (virtioInput ? 2 : 0) + (hasDataDisk ? 1 : 0);
		if (deviceCount > 8)
			throw new NotSupportedException("QEMU virt provides only eight VirtIO-MMIO buses.");
		var ramfb = MosaSettings.EmulatorGraphics.Equals("ramfb", StringComparison.OrdinalIgnoreCase);
		if (!ramfb && !MosaSettings.EmulatorGraphics.Equals("none", StringComparison.OrdinalIgnoreCase))
			throw new NotSupportedException("RISC-V Nova supports only Emulator.Graphics=none or ramfb.");
		if (ramfb && MosaSettings.EmulatorMemory != 256)
			throw new NotSupportedException("RISC-V ramfb desktop requires 256 MiB RAM.");
		if (MosaSettings.EmulatorFullScreen || MosaSettings.EmulatorHostScreen ||
			!MosaSettings.EmulatorNetwork.Equals("none", StringComparison.OrdinalIgnoreCase) && !virtioNetwork ||
			!MosaSettings.EmulatorInput.Equals("none", StringComparison.OrdinalIgnoreCase) && !virtioInput ||
			!string.IsNullOrEmpty(MosaSettings.EmulatorKernelCommandLine))
			throw new NotSupportedException("RISC-V Nova supports only validated VirtIO-MMIO devices and rejects full-screen, host-screen, or kernel append options.");
		if (MosaSettings.EmulatorDisplay && !ramfb)
			throw new NotSupportedException("RISC-V host display requires Emulator.Graphics=ramfb.");
		if (hasDataDisk && dataDisk.IndexOfAny(new[] { '"', '\r', '\n' }) >= 0)
			throw new ArgumentException("RISC-V data disk path contains an unsupported quote or newline", nameof(dataDisk));
		if (MosaSettings.OutputFile.IndexOfAny(new[] { '"', '\r', '\n' }) >= 0)
			throw new ArgumentException("RISC-V kernel path contains an unsupported quote or newline", nameof(MosaSettings.OutputFile));

		var arguments = new StringBuilder();
		arguments.Append("-M virt -m ").Append(MosaSettings.EmulatorMemory).Append("M -smp 1 -accel tcg,tb-size=64 -no-reboot");
		if (deviceCount != 0)
			arguments.Append(" -global virtio-mmio.force-legacy=off");
		if (ramfb)
			arguments.Append(" -device ramfb");
		var bus = 0;
		if (virtioNetwork)
			arguments.Append(" -netdev user,id=mosa-net -device virtio-net-device,netdev=mosa-net,bus=virtio-mmio-bus.").Append(bus++);
		if (virtioInput)
		{
			arguments.Append(" -device virtio-keyboard-device,id=mosa-kbd,bus=virtio-mmio-bus.").Append(bus++);
			arguments.Append(" -device virtio-mouse-device,id=mosa-mouse,bus=virtio-mmio-bus.").Append(bus++);
		}
		if (hasDataDisk)
		{
			arguments.Append(" -drive if=none,id=mosa-data,format=raw,readonly=on,file=").Append(QuoteApplicationArgument(dataDisk, nameof(dataDisk)));
			arguments.Append(" -device virtio-blk-device,drive=mosa-data,bus=virtio-mmio-bus.").Append(bus);
		}
		arguments.Append(MosaSettings.EmulatorDisplay && !MosaSettings.LauncherTest
			? RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? " -display cocoa" : " -display sdl"
			: " -display none");
		var serial = MosaSettings.EmulatorSerial;
		if (MosaSettings.LauncherSerial || MosaSettings.LauncherTest || !string.IsNullOrWhiteSpace(MosaSettings.SerialDebugLog))
			serial = "tcpserver";
		var console = !MosaSettings.OSBootOptions.Split(new[] { ',', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).Contains("ui=gui", StringComparer.Ordinal);
		if (console && serial is not ("pipe" or "tcpserver" or "tcpclient"))
			throw new NotSupportedException("RISC-V console input requires a pipe or TCP serial route.");
		if (serial == "pipe" && MosaSettings.EmulatorSerialPipe.IndexOfAny(new[] { '"', '\r', '\n' }) >= 0)
			throw new ArgumentException("Serial pipe path contains an unsupported quote or newline", nameof(MosaSettings.EmulatorSerialPipe));
		switch (serial)
		{
			case "pipe":
				arguments.Append(" -serial pipe:\"").Append(MosaSettings.EmulatorSerialPipe).Append('"');
				break;
			case "tcpserver":
				arguments.Append(" -serial tcp:").Append(MosaSettings.EmulatorSerialHost).Append(':').Append(MosaSettings.EmulatorSerialPort);
				arguments.Append(!string.IsNullOrWhiteSpace(MosaSettings.SerialDebugLog) ? ",server,wait" : ",server,nowait");
				break;
			case "tcpclient":
				arguments.Append(" -serial tcp:").Append(MosaSettings.EmulatorSerialHost).Append(':').Append(MosaSettings.EmulatorSerialPort);
				break;
			default:
				arguments.Append(" -serial null");
				break;
		}
		if (MosaSettings.EmulatorGDB)
			arguments.Append(" -S -gdb tcp::").Append(MosaSettings.GDBPort);
		arguments.Append(" -kernel ").Append(QuoteApplicationArgument(MosaSettings.OutputFile, nameof(MosaSettings.OutputFile)));
		return CreateApplicationProcess(MosaSettings.QemuRISCV64App, arguments.ToString());
	}

	private Process LaunchBochs()
	{
		OutputStatus("Launching Bochs");

		var logFile = Path.Combine(MosaSettings.TemporaryFolder, $"{Path.GetFileNameWithoutExtension(MosaSettings.ImageFile)}-bochs.log");
		var configFile = Path.Combine(MosaSettings.TemporaryFolder, $"{Path.GetFileNameWithoutExtension(MosaSettings.ImageFile)}.bxrc");

		var sb = new StringBuilder();

		sb.Append("megs: ");
		sb.AppendLine(MosaSettings.EmulatorMemory.ToString());

		sb.AppendLine("ata0: enabled=1,ioaddr1=0x1f0,ioaddr2=0x3f0,irq=14");
		sb.AppendLine("cpu: model=core2_penryn_t9600, count=1");
		sb.AppendLine("boot: cdrom,disk");

		sb.Append("log: \"");
		sb.Append(logFile);
		sb.AppendLine("\"");

		sb.Append("romimage: file=\"");
		sb.Append(MosaSettings.BochsBIOS);
		sb.AppendLine("\"");

		sb.Append("vgaromimage: file=\"");
		sb.Append(MosaSettings.BochsVGABIOS);
		sb.AppendLine("\"");

		if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux)) sb.AppendLine("display_library: x, options=gui_debug");

		sb.Append("ata0-master: type=disk,path=\"");
		sb.Append(MosaSettings.ImageFile);
		sb.AppendLine("\",biosdetect=none,cylinders=0,heads=0,spt=0");

		switch (MosaSettings.EmulatorGraphics)
		{
			case "vbe": sb.AppendLine("vga: extension=vbe"); break;
			case "cirrus": sb.AppendLine("vga: extension=cirrus"); break;
		}

		// FIXME: Bochs waits for the server to be available before starting the VM
		switch (MosaSettings.EmulatorSerial)
		{
			case "pipe":
				{
					sb.Append("com1: enabled=1, mode=pipe-server, dev=\"\\\\.\\pipe\\");
					sb.Append(MosaSettings.EmulatorSerialPipe);
					sb.AppendLine("\"");
					break;
				}
			case "tcpserver":
				{
					sb.Append("com1: enabled=1, mode=socket-server, dev=");
					sb.Append(MosaSettings.EmulatorSerialHost);
					sb.Append(':');
					sb.AppendLine(MosaSettings.EmulatorSerialPort.ToString());
					break;
				}
			case "tcpclient":
				{
					sb.Append("com1: enabled=1, mode=socket-client, dev=");
					sb.Append(MosaSettings.EmulatorSerialHost);
					sb.Append(':');
					sb.AppendLine(MosaSettings.EmulatorSerialPort.ToString());
					break;
				}
		}

		if (MosaSettings.EmulatorGDB)
		{
			// Untested
			sb.Append("gdbstub: enabled=1, port=");
			sb.Append(MosaSettings.GDBPort);
			sb.AppendLine(", text_base=0, data_base=0, bss_base=0");
		}

		File.WriteAllText(configFile, sb.ToString());

		return CreateApplicationProcess(MosaSettings.BochsApp, $"-q -f \"{configFile}\"");
	}

	private Process LaunchVMware()
	{
		OutputStatus("Launching VMware Workstation");

		var configFile = Path.Combine(MosaSettings.TemporaryFolder, Path.ChangeExtension(MosaSettings.ImageFile, ".vmx")!);
		var sb = new StringBuilder();

		sb.AppendLine(".encoding = \"windows-1252\"");
		sb.AppendLine("config.version = \"8\"");
		sb.AppendLine("virtualHW.version = \"17\"");

		sb.Append("memsize = \"");
		sb.Append(MosaSettings.EmulatorMemory);
		sb.AppendLine("\"");

		sb.Append("displayName = \"MOSA - ");
		sb.Append(Path.GetFileNameWithoutExtension(MosaSettings.SourceFiles[0]));
		sb.AppendLine("\"");

		sb.AppendLine("guestOS = \"other\"");
		sb.AppendLine("priority.grabbed = \"normal\"");
		sb.AppendLine("priority.ungrabbed = \"normal\"");
		sb.AppendLine("virtualHW.productCompatibility = \"hosted\"");
		sb.AppendLine("numvcpus = \"1\"");

		sb.Append("cpuid.coresPerSocket = \"");
		sb.Append(MosaSettings.EmulatorCores);
		sb.AppendLine("\"");

		sb.AppendLine("ide0:0.present = \"TRUE\"");

		sb.Append("ide0:0.fileName = \"");
		sb.Append(MosaSettings.ImageFile);
		sb.AppendLine("\"");

		sb.AppendLine("sound.present = \"TRUE\"");
		sb.AppendLine("sound.opl3.enabled = \"TRUE\"");
		sb.AppendLine("sound.virtualDev = \"sb16\"");

		sb.AppendLine("floppy0.present = \"FALSE\"");

		if (MosaSettings.EmulatorNetwork.Equals("vmxnet3", StringComparison.OrdinalIgnoreCase))
		{
			sb.AppendLine("ethernet0.present = \"TRUE\"");
			sb.AppendLine("ethernet0.virtualDev = \"vmxnet3\"");
			sb.AppendLine("ethernet0.connectionType = \"nat\"");
		}
		else if (MosaSettings.EmulatorNetwork.Equals("e1000e", StringComparison.OrdinalIgnoreCase))
		{
			sb.AppendLine("ethernet0.present = \"TRUE\"");
			sb.AppendLine("ethernet0.virtualDev = \"e1000e\"");
			sb.AppendLine("ethernet0.connectionType = \"nat\"");
		}
		else if (MosaSettings.EmulatorNetwork.Equals("e1000", StringComparison.OrdinalIgnoreCase)
			|| MosaSettings.EmulatorNetwork.Equals("e1000-82545em", StringComparison.OrdinalIgnoreCase))
		{
			sb.AppendLine("ethernet0.present = \"TRUE\"");
			sb.AppendLine("ethernet0.virtualDev = \"e1000\"");
			sb.AppendLine("ethernet0.connectionType = \"nat\"");
		}

		// COM1
		if (!string.IsNullOrEmpty(MosaSettings.EmulatorSerial) && MosaSettings.EmulatorSerial == "pipe")
		{
			sb.AppendLine("serial1.present = \"TRUE\"");
			sb.AppendLine("serial1.yieldOnMsrRead = \"FALSE\"");
			sb.AppendLine("serial1.fileType = \"pipe\"");

			sb.Append("serial1.fileName = \"\\\\.\\pipe\\");
			sb.Append(MosaSettings.EmulatorSerialPipe);
			sb.AppendLine("\"");

			sb.AppendLine("serial1.pipe.endPoint = \"server\"");
			sb.AppendLine("serial1.tryNoRxLoss = \"FALSE\"");

			// FUTURE - when adding TCP instead of PIPE support (TCP is preferred)
			//serial0.present = "TRUE"
			//serial0.yieldOnMsrRead = "TRUE"
			//serial0.fileType = "network"
			//serial0.fileName = "telnet://192.168.1.2:2001"
		}

		File.WriteAllText(configFile, sb.ToString());

		var args = $"\"{configFile}\" -x -q";

		if (!string.IsNullOrWhiteSpace(MosaSettings.VmwareWorkstationApp))
			return CreateApplicationProcess(MosaSettings.VmwareWorkstationApp, args);

		if (!string.IsNullOrWhiteSpace(MosaSettings.VmwarePlayerApp))
			return CreateApplicationProcess(MosaSettings.VmwarePlayerApp, args);

		OutputStatus("ERROR: VMware Workstation or Player executable was not found.");
		IsSuccessful = false;
		return null;
	}

	private Process LaunchVirtualBox()
	{
		OutputStatus("Launching VirtualBox");

		if (GetOutput(LaunchApplication(MosaSettings.VirtualBoxApp, "list vms")).Contains(MosaSettings.OSName))
		{
			var newFile = Path.ChangeExtension(MosaSettings.ImageFile, "bak");

			// Janky way of keeping the image file
			File.Move(MosaSettings.ImageFile, newFile);

			// Delete the VM first
			LaunchApplication(MosaSettings.VirtualBoxApp, $"unregistervm {MosaSettings.OSName} --delete").WaitForExit();

			// Restore the image file
			File.Move(newFile, MosaSettings.ImageFile);
		}

		LaunchApplication(MosaSettings.VirtualBoxApp, $"createvm --name {MosaSettings.OSName} --ostype Other --register").WaitForExit();
		LaunchApplication(MosaSettings.VirtualBoxApp, $"modifyvm {MosaSettings.OSName} --memory {MosaSettings.EmulatorMemory} --cpus {MosaSettings.EmulatorCores} --graphicscontroller vmsvga").WaitForExit();

		if (MosaSettings.EmulatorNetwork.Equals("e1000", StringComparison.OrdinalIgnoreCase))
			LaunchApplication(MosaSettings.VirtualBoxApp, $"modifyvm {MosaSettings.OSName} --nic1 nat --nictype1 82540EM").WaitForExit();
		else if (MosaSettings.EmulatorNetwork.Equals("e1000-82545em", StringComparison.OrdinalIgnoreCase))
			LaunchApplication(MosaSettings.VirtualBoxApp, $"modifyvm {MosaSettings.OSName} --nic1 nat --nictype1 82545EM").WaitForExit();
		else if (MosaSettings.EmulatorNetwork.Equals("virtio-net", StringComparison.OrdinalIgnoreCase))
			LaunchApplication(MosaSettings.VirtualBoxApp, $"modifyvm {MosaSettings.OSName} --nic1 nat --nictype1 virtio").WaitForExit();
		LaunchApplication(MosaSettings.VirtualBoxApp, $"storagectl {MosaSettings.OSName} --name Controller --add ide --controller PIIX4").WaitForExit();
		LaunchApplication(MosaSettings.VirtualBoxApp, $"storageattach {MosaSettings.OSName} --storagectl Controller --port 0 --device 0 --type hdd --medium \"{MosaSettings.ImageFile}\"").WaitForExit();

		return CreateApplicationProcess(MosaSettings.VirtualBoxApp, $"startvm {MosaSettings.OSName}");
	}

	private void LaunchDebugger()
	{
		// FIXME!!!
		var sb = new StringBuilder();

		sb.Append("-output-debug-file ");
		sb.Append(Path.Combine(MosaSettings.TemporaryFolder, Path.ChangeExtension(MosaSettings.ImageFile, ".debug")!));
		sb.Append(' ');
		sb.Append("-gdb-host ");
		sb.Append(MosaSettings.GDBHost);
		sb.Append(' ');
		sb.Append("-gdb-port ");
		sb.Append(MosaSettings.GDBPort);
		sb.Append(' ');
		sb.Append("-image \"");
		sb.Append(MosaSettings.ImageFile);
		sb.Append('"');

		LaunchApplication("Mosa.Tool.Debugger.exe", sb.ToString());
	}

	private void LaunchGDB()
	{
		var gdbScript = Path.Combine(MosaSettings.TemporaryFolder, Path.GetFileNameWithoutExtension(MosaSettings.ImageFile) + ".gdb");

		var symbol = Linker.EntryPoint;
		var breakAddress = symbol.VirtualAddress;

		var sb = new StringBuilder();

		sb.Append("target remote localhost:");
		sb.Append(MosaSettings.GDBPort);
		sb.AppendLine();

		sb.AppendLine("set confirm off ");
		sb.AppendLine("set disassemble-next-line on");
		sb.AppendLine("set disassembly-flavor intel");
		sb.AppendLine("set pagination off");

		sb.Append("break *0x");
		sb.AppendLine(breakAddress.ToString("x"));

		sb.AppendLine("c");

		var script = sb.ToString();

		File.WriteAllText(gdbScript, script);

		OutputStatus($"Created configuration file: {gdbScript}");
		OutputStatus("==================");
		OutputStatus(script);
		OutputStatus("==================");

		sb.Clear();
		sb.Append("-d \"");
		sb.Append(MosaSettings.TemporaryFolder);
		sb.Append("\" -s \"");
		sb.Append(Path.Combine(MosaSettings.TemporaryFolder, Path.ChangeExtension(MosaSettings.ImageFile, ".bin")!));
		sb.Append("\" -x \"");
		sb.Append(gdbScript);
		sb.Append('"');

		LaunchConsoleApplication(MosaSettings.GDBApp, sb.ToString());
	}
}
