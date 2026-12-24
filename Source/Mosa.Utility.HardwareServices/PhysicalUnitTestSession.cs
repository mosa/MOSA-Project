// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace Mosa.Utility.HardwareServices;

/// <summary>Options for a single physical x86 PXE unit-test session.</summary>
public sealed class PhysicalUnitTestOptions
{
	public required IPAddress Address { get; init; }
	public required PhysicalAddress TargetMac { get; init; }
	public required string SerialPort { get; init; }
	public required string IpxeFile { get; init; }
	public required string MemdiskFile { get; init; }
	public required string OutputDirectory { get; init; }
	public required string TestFilter { get; init; }
	public required string HardwareTool { get; init; }
	public required string TestRunner { get; init; }
	public int Optimization { get; init; }
	public int SerialTcpPort { get; init; } = 4000;
	public int ReadyTimeoutSeconds { get; init; } = 300;
	public int CompileTimeoutSeconds { get; init; } = 900;
}

internal interface IPhysicalSessionChild
{
	string Name { get; }
	bool HasExited { get; }
	int ExitCode { get; }
	Task Exited { get; }
	Task WaitForAsync(string marker, TimeSpan timeout, IEnumerable<IPhysicalSessionChild> children, CancellationToken token);
	Task StopAsync();
}

/// <summary>Coordinates the existing hardware services and host-driven test runner.</summary>
public static class PhysicalUnitTestSession
{
	public static Task RunAsync(PhysicalUnitTestOptions options, Action<string> output, CancellationToken token)
		=> RunAsync(options, output, token, (name, file, args, emit) => new Child(name, file, args, emit));

	internal static async Task RunAsync(PhysicalUnitTestOptions options, Action<string> output, CancellationToken token,
		Func<string, string, IEnumerable<string>, Action<string>, IPhysicalSessionChild> createChild)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(output);
		Validate(options);
		var directory = Path.GetFullPath(options.OutputDirectory);
		var parent = Path.GetDirectoryName(directory) ?? throw new ArgumentException("Run directory must have a parent directory.");

		Directory.CreateDirectory(parent);
		var temporary = Path.Combine(parent, $".mosa-session-{Guid.NewGuid():N}");

		Directory.CreateDirectory(temporary);

		try
		{
			Directory.Move(temporary, directory);
		}

		finally
		{
			if (Directory.Exists(temporary)) Directory.Delete(temporary);
		}

		var stage = Path.Combine(directory, "pxe");
		var runtime = Path.Combine(directory, "runtime");

		Directory.CreateDirectory(stage);
		Directory.CreateDirectory(runtime);
		File.Copy(options.IpxeFile, Path.Combine(stage, "undionly.kpxe"));
		File.Copy(options.MemdiskFile, Path.Combine(stage, "memdisk"));
		await File.WriteAllTextAsync(Path.Combine(stage, "boot.ipxe"), "#!ipxe\nkernel memdisk harddisk raw\ninitrd unit-tests.img\nboot\n", Encoding.ASCII, token);
		var image = Path.Combine(stage, "unit-tests.img");
		using var log = new StreamWriter(new FileStream(Path.Combine(directory, "session.log"), FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { AutoFlush = true };
		var logLock = new object();

		void Emit(string message)
		{
			lock (logLock)
			{
				output(message);
				log.WriteLine(message);
			}
		}

		var children = new List<IPhysicalSessionChild>();

		IPhysicalSessionChild Start(string name, string file, params string[] args)
		{
			var child = createChild(name, file, args, Emit);

			children.Add(child);
			return child;
		}

		Exception originalError = null;

		try
		{
			var bridge = Start("serial", options.HardwareTool, "serial", options.SerialPort, "127.0.0.1", options.SerialTcpPort.ToString());

			await bridge.WaitForAsync("waiting for one TCP client", TimeSpan.FromSeconds(15), children, token);
			var runner = Start("tests", options.TestRunner, "-x86", $"-o{options.Optimization}", "-check", "-filter", options.TestFilter,
				"-image", image, "-physical-tcp", "127.0.0.1", options.SerialTcpPort.ToString(),
				"-s", $"DefaultFolder={runtime}", "-s", $"TemporaryFolder={runtime}", "-s", $"Image.Folder={runtime}",
				"-s", $"UnitTest.Connection.TimeOut={options.ReadyTimeoutSeconds * 1000}");

			await runner.WaitForAsync("Physical unit-test image ready:", TimeSpan.FromSeconds(options.CompileTimeoutSeconds), children, token);
			if (!File.Exists(image) || new FileInfo(image).Length == 0)
				throw new IOException("The compiled unit-test image is missing or empty.");
			await bridge.WaitForAsync("Serial client connected", TimeSpan.FromSeconds(15), children, token);
			var tftp = Start("tftp", options.HardwareTool, "tftp", options.Address.ToString(), "69", stage);

			await tftp.WaitForAsync("TFTP listening", TimeSpan.FromSeconds(15), children, token);

			foreach (var port in new[] { 67, 4011 })
			{
				var proxy = Start($"dhcp-{port}", options.HardwareTool, "proxydhcp", options.Address.ToString(), port.ToString(),
					options.Address.ToString(), options.TargetMac.ToString(), "undionly.kpxe", "BOOTX64.EFI", "boot.ipxe");

				await proxy.WaitForAsync("ProxyDHCP listening", TimeSpan.FromSeconds(15), children, token);
			}

			Emit("[physical] Services ready. Start the target's BIOS PXE boot now; no power command was sent.");
			while (!runner.HasExited)
			{
				await Task.Delay(200, token);
				foreach (var child in children)
				{
					if (child == runner || !child.HasExited) continue;
					if (child == bridge)
					{
						await Task.WhenAny(runner.Exited, Task.Delay(2000, token));
						if (runner.HasExited) break;
					}

					throw new IOException($"{child.Name} exited unexpectedly (code {child.ExitCode}).");
				}
			}

			await runner.Exited;
			if (runner.ExitCode != 0)
				throw new IOException($"Unit tests failed or were incomplete (exit {runner.ExitCode}).");
			foreach (var child in children)
				if (child != runner && child != bridge && child.HasExited)
					throw new IOException($"{child.Name} exited unexpectedly (code {child.ExitCode}).");
			Emit("[physical] Unit-test runner reported success.");
		}

		catch (Exception ex) when (ex is IOException or InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception or OperationCanceledException or UnauthorizedAccessException)
		{
			originalError = ex;
			Emit($"[physical] ERROR: {ex.Message}");
			throw;
		}

		finally
		{
			var errors = new List<Exception>();

			foreach (var child in children.AsEnumerable().Reverse())
			{
				try { await child.StopAsync(); }
				catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
				{
					Emit($"[physical] ERROR: Could not stop {child.Name}: {ex.Message}");
					errors.Add(ex);
				}
			}

			if (errors.Count != 0)
			{
				if (originalError != null) errors.Insert(0, originalError);
				throw new AggregateException("One or more session processes could not be stopped.", errors);
			}
		}
	}

	private static void Validate(PhysicalUnitTestOptions options)
	{
		ArgumentNullException.ThrowIfNull(options.Address);
		ArgumentNullException.ThrowIfNull(options.TargetMac);
		var address = options.Address;

		if (address.AddressFamily != AddressFamily.InterNetwork || address.Equals(IPAddress.Any) || IPAddress.IsLoopback(address) || address.GetAddressBytes()[0] >= 224)
			throw new ArgumentException("PXE address must be a specific non-loopback unicast IPv4 address.");
		var mac = options.TargetMac.GetAddressBytes();

		if (mac.Length != 6 || (mac[0] & 1) != 0 || Array.TrueForAll(mac, b => b == 0))
			throw new ArgumentException("Target MAC must be a nonzero unicast Ethernet address.");
		ArgumentException.ThrowIfNullOrWhiteSpace(options.SerialPort);
		ArgumentException.ThrowIfNullOrWhiteSpace(options.TestFilter);
		ArgumentException.ThrowIfNullOrWhiteSpace(options.OutputDirectory);
		if (options.Optimization is < 0 or > 9 || options.SerialTcpPort is < 1 or > 65535 || options.ReadyTimeoutSeconds is < 1 or > 2147483 || options.CompileTimeoutSeconds <= 0)
			throw new ArgumentException("Invalid optimization level, port or timeout.");
		foreach (var file in new[] { options.IpxeFile, options.MemdiskFile, options.HardwareTool, options.TestRunner })
			if (!File.Exists(file)) throw new FileNotFoundException("Required file not found.", file);
	}

	private sealed class Child : IPhysicalSessionChild
	{
		private readonly Process process;
		private readonly object sync = new();
		private readonly HashSet<string> readiness = new(StringComparer.Ordinal);
		private readonly Action<string> emit;
		private readonly Task stdout;
		private readonly Task stderr;
		public string Name { get; }
		public bool HasExited => process.HasExited;
		public int ExitCode => process.ExitCode;
		public Task Exited { get; }

		public Child(string name, string assembly, IEnumerable<string> arguments, Action<string> emit)
		{
			Name = name;
			this.emit = emit;
			var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };

			start.ArgumentList.Add(assembly);
			foreach (var argument in arguments) start.ArgumentList.Add(argument);
			process = Process.Start(start) ?? throw new IOException($"Unable to start {name}.");
			stdout = ReadAsync(process.StandardOutput);
			stderr = ReadAsync(process.StandardError);
			Exited = WaitForExitAsync();
		}

		private async Task ReadAsync(StreamReader reader)
		{
			while (await reader.ReadLineAsync() is { } line)
			{
				foreach (var marker in new[] { "waiting for one TCP client", "Serial client connected", "Physical unit-test image ready:", "TFTP listening", "ProxyDHCP listening" })
					if (line.Contains(marker, StringComparison.Ordinal))
						lock (sync) readiness.Add(marker);
				emit($"[{Name}] {line}");
			}
		}

		private async Task WaitForExitAsync()
		{
			await process.WaitForExitAsync();
			await Task.WhenAll(stdout, stderr);
		}

		public async Task WaitForAsync(string marker, TimeSpan timeout, IEnumerable<IPhysicalSessionChild> children, CancellationToken token)
		{
			var watch = Stopwatch.StartNew();

			while (watch.Elapsed < timeout)
			{
				foreach (var child in children)
					if (child.HasExited) throw new IOException($"{child.Name} exited before readiness (code {child.ExitCode}).");
				lock (sync)
					if (readiness.Contains(marker)) return;
				await Task.Delay(100, token);
			}

			throw new TimeoutException($"Timed out waiting for {Name}: {marker}");
		}

		public async Task StopAsync()
		{
			try
			{
				try
				{
					if (!process.HasExited) process.Kill(true);
				}
				catch (InvalidOperationException) when (process.HasExited) { }
				await Exited;
			}
			finally { process.Dispose(); }
		}
	}
}
