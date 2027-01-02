// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Mosa.Utility.Configuration;
using Mosa.Utility.Launcher;

namespace Mosa.Utility.Lab;

// A running QEMU child for one virtual-qemu device: the launch
// formulation from device.txt (spec 11.1), the QMP connection the
// lab holds for the child's whole life, and the serial channel -
// a TCP chardev QEMU serves and the lab connects to, with QEMU
// itself writing the capture file (armed at launch, before the
// guest can emit a byte: spec 10.2).
public sealed class QemuDevice : IDisposable
{
	private readonly Device device;
	private readonly object serialLock = new object();
	private readonly object exitLock = new object();

	private Process process;
	private QmpClient qmp;
	private Socket serialSocket;
	private NetworkStream serialStream;
	private Task exitWatcher = Task.CompletedTask;
	private bool disposed;
	private volatile bool monitored;
	private int exitReported;

	internal QemuDevice(Device device)
	{
		this.device = device;
	}

	// Not Process.HasExited: on Windows that turns true once an exit code is
	// set, while the dying process can still hold the disk image open.
	public bool IsRunning => !disposed && process != null && !process.WaitForExit(0);

	public int Pid => process?.Id ?? 0;

	public DateTimeOffset Started { get; private set; }

	public string GdbEndpoint { get; private set; }

	public QmpClient Qmp => qmp ?? throw new InvalidOperationException("QEMU is not running.");

	public event Action<byte[]> SerialReceived;

	public event Action<int> Exited;

	public static string FindExecutable(DeviceConfig config)
	{
		if (!string.IsNullOrEmpty(config.QemuExe))
			return config.QemuExe;

		var name = config.Platform?.ToLowerInvariant() switch
		{
			"arm64" => "qemu-system-aarch64",
			"arm32" => "qemu-system-arm",
			"riscv64" => "qemu-system-riscv64",
			"x86" => "qemu-system-i386",
			_ => "qemu-system-x86_64",
		};

		return AppLocations.FindQemuExecutable(config.Platform) ?? name;
	}

	// The MOSA ARM64 kernel needs GICv3; QEMU's virt machine defaults to GICv2.
	internal static string MachineFor(string platform, string machine)
		=> platform == "arm64" && (machine == "virt" || machine.StartsWith("virt,", StringComparison.Ordinal)) && !machine.Contains("gic-version=", StringComparison.Ordinal)
			? machine + ",gic-version=3"
			: machine;

	internal static void AddCpuArgument(ICollection<string> args, DeviceConfig config, string generation)
	{
		var cpu = config.QemuCpu;

		if (string.IsNullOrEmpty(cpu) && config.Platform?.ToLowerInvariant() is null or "" or "x86" or "x64")
		{
			cpu = generation?.ToLowerInvariant() switch
			{
				"base" => "core2duo",
				"sandybridge" => "SandyBridge",
				_ => "Haswell"
			};
		}

		if (!string.IsNullOrEmpty(cpu))
		{
			args.Add("-cpu");
			args.Add(cpu);
		}
	}

	private static int FreePort()
	{
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		listener.Stop();
		return port;
	}

	internal static bool CanUseUnixSocket(string path)
	{
		if (OperatingSystem.IsWindows())
			return false;
		try
		{
			_ = new UnixDomainSocketEndPoint(path);
			return true;
		}
		catch (ArgumentOutOfRangeException)
		{
			return false;
		}
	}

	public void Start(LabHost host, string artifactPath, string serialLogPath)
	{
		var config = device.Config ?? throw new LabException("bad-config", device.ConfigError ?? "The device has no usable configuration.");

		Directory.CreateDirectory(device.InstanceFolder);

		var serialSocketPath = Path.Combine(device.InstanceFolder, "qemu-serial.sock");
		var qmpSocketPath = Path.Combine(device.InstanceFolder, "qemu-qmp.sock");
		if (!OperatingSystem.IsWindows() && CanUseUnixSocket(serialSocketPath) && CanUseUnixSocket(qmpSocketPath))
		{
			SerialSocketPath = serialSocketPath;
			qmp = new QmpClient(qmpSocketPath);
		}
		else
		{
			// Unix domain socket paths are bounded (108 bytes including the
			// terminator on Linux). Long lab homes must remain usable; TCP
			// endpoints are recorded and understood by reconciliation too.
			SerialPort = FreePort();
			qmp = new QmpClient();
		}

		var gdbPort = config.QemuGdb switch
		{
			"auto" => FreePort(),
			null or "" or "off" => 0,
			var port => int.TryParse(port, out var parsed) ? parsed : throw new LabException("bad-value", $"qemu-gdb \"{port}\" is not a port, \"auto\", or \"off\"."),
		};

		// Preserve inherited diagnostics without creating a separate Windows console.
		var start = new ProcessStartInfo(FindExecutable(config))
		{
			UseShellExecute = false,
			CreateNoWindow = true,
		};

		var args = start.ArgumentList;
		args.Add("-name");
		args.Add($"mosa-lab-{host.InstanceId}-{device.Name}-{host.NextQemuSequence()}");
		args.Add("-display");
		args.Add(string.IsNullOrEmpty(config.QemuDisplay) ? "none" : config.QemuDisplay);

		(int Width, int Height)? displaySize = null;

		if (OperatingSystem.IsWindows() && IsLocalDisplay(config.QemuDisplay))
		{
			try
			{
				var screen = WindowsHostDisplay.GetScreenSize(false);
				displaySize = GetDefaultDisplaySize(screen.Width, screen.Height);
				AddDisplayDefaults(args, config, displaySize.Value.Width, displaySize.Value.Height);
			}
			catch (Exception exception) when (exception is InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception)
			{
				host.Log.Write("qemu", $"device {device.Name}: unable to determine the primary display size: {exception.Message}");
			}
		}

		if (!string.IsNullOrEmpty(config.QemuMachine)) { args.Add("-machine"); args.Add(MachineFor(config.Platform, config.QemuMachine)); }

		string generation = null;

		if (string.IsNullOrEmpty(config.QemuCpu) && config.Platform?.ToLowerInvariant() is null or "" or "x86" or "x64")
		{
			var run = device.ActiveRun;
			generation = run != null ? run.Image?.Generation : DeviceImage.Load(device.Folder)?.Generation;
		}

		AddCpuArgument(args, config, generation);

		if (!string.IsNullOrEmpty(config.QemuSmp)) { args.Add("-smp"); args.Add(config.QemuSmp); }
		if (!string.IsNullOrEmpty(config.QemuMemory)) { args.Add("-m"); args.Add(config.QemuMemory); }

		if (string.Equals(config.QemuFirmware, "uefi", StringComparison.OrdinalIgnoreCase))
		{
			if (string.IsNullOrEmpty(config.QemuFirmwareFile))
				throw new LabException("bad-config", $"Device {device.Name} sets qemu-firmware=uefi but no qemu-firmware-file (the EDK2 firmware image) - the two go together.");

			args.Add("-drive");
			args.Add($"if=pflash,format=raw,readonly=on,file={config.QemuFirmwareFile}");
		}

		if (string.Equals(config.QemuBoot, "kernel", StringComparison.OrdinalIgnoreCase))
		{
			// Direct kernel boot (the Launcher's ImageFormat=bin
			// form; microvm rides on it): no disk at all, the
			// staged artifact IS the kernel.
			args.Add("-kernel");
			args.Add(artifactPath);

			if (!string.IsNullOrEmpty(config.QemuAppend))
			{
				args.Add("-append");
				args.Add(config.QemuAppend);
			}
		}
		else if (string.Equals(config.QemuBoot, "drive", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(config.QemuBoot))
		{
			// The drive form follows the architecture, as the
			// Launcher's Starter shapes it: ide on x86/x64,
			// virtio-blk on the arm64 and riscv64 virt machines, the machine's
			// default on arm32.
			switch (device.Config.Platform)
			{
				case "arm64":
				case "riscv64":
					args.Add("-drive");
					args.Add($"if=none,id=mosa-disk,format=raw,file={artifactPath}");
					args.Add("-device");
					args.Add("virtio-blk-device,drive=mosa-disk");
					break;

				case "arm32":
					args.Add("-drive");
					args.Add($"format=raw,file={artifactPath}");
					break;

				default:
					args.Add("-drive");
					args.Add($"file={artifactPath},if=ide,format={(artifactPath.EndsWith(".qcow2") ? "qcow2" : "raw")}");
					break;
			}
		}
		else
		{
			throw new LabException("bad-value", $"qemu-boot \"{config.QemuBoot}\" is not \"drive\" or \"kernel\".");
		}
		var nic = string.IsNullOrEmpty(config.QemuNic) ? "e1000" : config.QemuNic;
		args.Add("-nic");
		args.Add($"user,model={nic},mac={device.Mac.Replace('-', ':')}");

		// QEMU's network boot ROMs are x86 only; ARM64 firmware just complains about them.
		if (config.Platform == "arm64")
		{
			args.Add("-global");
			args.Add($"{nic}.romfile=");
		}

		args.Add("-chardev");
		args.Add(SerialSocketPath != null
			? $"socket,id=ser0,path={SerialSocketPath},server=on,wait=on,logfile={serialLogPath}"
			: $"socket,id=ser0,host=127.0.0.1,port={SerialPort},server=on,wait=on,logfile={serialLogPath}");
		args.Add("-serial");
		args.Add("chardev:ser0");
		args.Add("-qmp");
		args.Add(qmp.Argument);
		args.Add("-pidfile");
		args.Add(Path.Combine(device.InstanceFolder, "qemu.pid"));

		if (gdbPort > 0)
		{
			// -S: the guest starts paused, as the Launcher's
			// GDB mode does - a debugger is expected to be the
			// thing that lets it run.
			args.Add("-S");
			args.Add("-gdb");
			args.Add($"tcp::{gdbPort}");
			GdbEndpoint = $"tcp://{host.LabIp}:{gdbPort}";
		}

		if (!string.IsNullOrEmpty(config.QemuExtra))
		{
			foreach (var extra in config.QemuExtra.Split(' ', StringSplitOptions.RemoveEmptyEntries))
				args.Add(extra);
		}

		try
		{
			process = Process.Start(start);
			Started = process.StartTime;
		}
		catch (Exception exception)
		{
			qmp?.Dispose();
			qmp = null;
			throw new LabException("internal", $"Could not start {start.FileName}: {exception.Message}");
		}

		// The serial chardev uses wait=on, so connect before waiting for QMP.
		_ = ConnectSerialAsync(host);

		try
		{
			qmp.AcceptAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
		}
		catch (Exception exception) when (exception is OperationCanceledException or SocketException or IOException or System.Text.Json.JsonException or ObjectDisposedException)
		{
			host.Log.Write("qemu", $"device {device.Name}: QMP did not confirm startup: {exception.Message}");

			try
			{
				StopAsync(true).GetAwaiter().GetResult();
			}
			catch (Exception cleanupException) when (cleanupException is IOException or InvalidOperationException or ObjectDisposedException or System.ComponentModel.Win32Exception)
			{
				host.Log.Write("qemu", $"device {device.Name}: failed to stop QEMU after QMP startup failure: {cleanupException.Message}");
			}

			qmp?.Dispose();
			qmp = null;
			throw new LabException("internal", $"QEMU did not confirm startup for device {device.Name}.");
		}

		monitored = true;
		exitWatcher = WatchExitAsync();

		// Positioning waits on the guest's display mode, so it must not delay the power-on confirmation.
		if (displaySize.HasValue)
			_ = Task.Run(() => PositionWindow(host, process, displaySize.Value));
	}

	private void PositionWindow(LabHost host, Process child, (int Width, int Height) size)
	{
		try
		{
			WindowsHostDisplay.PositionWindow(child, size.Width, size.Height, positionBeforeResize: true);
		}
		catch (Exception exception) when (exception is InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception)
		{
			if (!disposed)
				host.Log.Write("qemu", $"device {device.Name}: unable to position the QEMU window: {exception.Message}");
		}
	}

	internal static bool IsLocalDisplay(string display)
	{
		var backend = display?.Split(',')[0];

		return backend is "gtk" or "sdl";
	}

	internal static (int Width, int Height) GetDefaultDisplaySize(int width, int height)
		=> ((int)((long)width * 80 / 100), (int)((long)height * 80 / 100));

	internal static void AddDisplayDefaults(IList<string> args, DeviceConfig config, int width, int height)
	{
		if (config.Platform is not ("x86" or "x64"))
			return;

		var extra = config.QemuExtra ?? string.Empty;
		var driver = extra.Contains("virtio-vga", StringComparison.OrdinalIgnoreCase) || extra.Contains("-vga virtio", StringComparison.OrdinalIgnoreCase)
			? "virtio-vga" : "VGA";

		args.Add("-global");
		args.Add($"{driver}.xres={width}");
		args.Add("-global");
		args.Add($"{driver}.yres={height}");
	}

	private async Task ConnectSerialAsync(LabHost host)
	{
		for (var attempt = 0; attempt < 50; attempt++)
		{
			try
			{
				serialSocket = new Socket(SerialSocketPath != null ? AddressFamily.Unix : AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Unspecified);

				if (SerialSocketPath != null)
					await serialSocket.ConnectAsync(new UnixDomainSocketEndPoint(SerialSocketPath));
				else
					await serialSocket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, SerialPort));

				break;
			}
			catch (SocketException)
			{
				serialSocket?.Dispose();
				serialSocket = null;

				if (!IsRunning)
					return;

				await Task.Delay(200);
			}
		}

		if (serialSocket == null)
		{
			host.Log.Write("qemu", $"device {device.Name}: serial did not connect; stopping QEMU.");
			await StopAsync(true);
			return;
		}

		serialStream = new NetworkStream(serialSocket, true);

		var buffer = new byte[4096];

		try
		{
			while (true)
			{
				var read = await serialStream.ReadAsync(buffer, 0, buffer.Length);

				if (read == 0)
					return;

				SerialReceived?.Invoke(buffer.AsSpan(0, read).ToArray());
			}
		}
		catch (Exception)
		{
			// The child exited or the lab is tearing down.
		}
	}

	internal int SerialPort { get; set; }

	internal string SerialSocketPath { get; set; }

	private async Task WatchExitAsync()
	{
		await process.WaitForExitAsync();
		ReportExit();
	}

	// Raises Exited once, whether the exit watcher or the lab's periodic check saw it first.
	internal void ReportExit()
	{
		lock (exitLock)
		{
			// The reported flag is tested first: a reported process may already be disposed.
			if (!monitored || exitReported != 0 || !process.WaitForExit(0))
				return;

			exitReported = 1;
			process.WaitForExit(); // The async wait can return before handles close (see IsRunning).
			var code = process.ExitCode;

			qmp?.Dispose();
			serialStream?.Dispose();
			serialSocket?.Dispose();
			Exited?.Invoke(code);
		}
	}

	// Lets tests stand in any child process for QEMU.
	internal void Attach(Process child)
	{
		process = child;
		monitored = true;
	}

	public void SendSerial(byte[] bytes)
	{
		lock (serialLock)
		{
			if (serialStream == null)
				throw new LabException("no-serial", $"Device {device.Name} has no connected serial channel.");

			serialStream.Write(bytes, 0, bytes.Length);
		}
	}

	// QMP quit first, then kill (spec 16.2): the graceful path is
	// always attempted, the forceful one always available.
	public async Task StopAsync(bool force)
	{
		if (!IsRunning)
			return;

		if (!force && qmp != null && qmp.Connected)
		{
			try
			{
				await Task.Run(qmp.Quit).WaitAsync(TimeSpan.FromSeconds(3));
			}
			catch (Exception exception) when (exception is IOException or TimeoutException or ObjectDisposedException)
			{
				// Fall through to the kill.
			}
		}

		using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(3));

		try
		{
			await process.WaitForExitAsync(cancel.Token);
		}
		catch (OperationCanceledException)
		{
			try
			{
				process.Kill(true);
			}
			catch (InvalidOperationException) when (process.HasExited)
			{
			}

			await process.WaitForExitAsync();
		}

		process.WaitForExit();
	}

	public void Dispose()
	{
		if (disposed)
			return;

		disposed = true;

		if (process != null)
		{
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

		try
		{
			exitWatcher.GetAwaiter().GetResult();
			ReportExit();
		}
		finally
		{
			qmp?.Dispose();
			serialStream?.Dispose();
			serialSocket?.Dispose();
			process?.Dispose();
		}
	}
}
