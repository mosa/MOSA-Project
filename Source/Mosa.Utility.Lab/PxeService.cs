// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;

namespace Mosa.Utility.Lab;

// The lab's PXE face (spec 14): ProxyDHCP on 67 and 4011 and
// TFTP on 69, all on the lab's LAN address, serving the home
// folder itself - the per-device boot file path in the DHCP
// answer identifies the instance directory, combining staged
// files with the virtual BIOS boot program and per-device config.
// Started lazily: a lab with no physical devices never opens the ports.
public sealed class PxeService : IDisposable
{
	private readonly LabHost host;
	private readonly CancellationTokenSource shutdown = new CancellationTokenSource();

	private bool started;

	internal PxeService(LabHost host)
	{
		this.host = host;
	}

	public bool Available { get; private set; }

	public string UnavailableReason { get; private set; }

	public static string BootProgramFor(string arch, bool uefi) => (arch, uefi) switch
	{
		("arm64", _) => "BOOTAA64.EFI",
		(_, true) => "BOOTX64.EFI",
		(_, false) => "limine-bios-pxe.bin",
	};

	// UEFI boot programs are emitted into <home>/pxe at first need.
	// The BIOS PXE program is served directly from the embedded resource.
	public void EmitStatics()
	{
		var folder = Path.Combine(host.Options.Home, "pxe");
		Directory.CreateDirectory(folder);

		foreach (var name in new[] { "BOOTX64.EFI", "BOOTAA64.EFI" })
		{
			var path = Path.Combine(folder, name);

			if (File.Exists(path))
				continue;

			using var resource = typeof(PxeService).Assembly.GetManifestResourceStream("Pxe." + name);

			if (resource == null)
			{
				host.Log.Write("pxe", $"embedded resource Pxe.{name} is missing; {name} was not emitted.");
				continue;
			}

			using var file = File.Create(path);
			resource.CopyTo(file);
			host.Log.Write("pxe", $"emitted {name} into the pxe folder.");
		}
	}

	// Stage the UEFI program beside the kernel; the PXE config stays in memory.
	public void CopyBootPrograms(Device device)
	{
		var pxe = Path.Combine(host.Options.Home, "pxe");

		if (!Directory.Exists(pxe))
			EmitStatics();

		var programs = device.Config?.Platform == "arm64"
			? new[] { "BOOTAA64.EFI" }
			: new[] { "BOOTX64.EFI" };

		foreach (var program in programs)
		{
			var source = Path.Combine(pxe, program);

			if (File.Exists(source))
				File.Copy(source, Path.Combine(device.InstanceFolder, program), true);
		}
	}

	public void EnsureStarted()
	{
		if (started)
			return;

		using var biosProgram = OpenBiosProgram();
		using var biosStage = OpenBiosStage();
		started = true;
		EmitStatics();

		var address = IPAddress.Parse(host.LabIp);
		var token = shutdown.Token;
		var output = (string line) => host.Log.Write("pxe", line);

		Available = true;
		Watch(ProxyDhcpServer.RunAsyncWithArchitecture(address, 67, address, Targets, BootFileFor, output, token, OnPxeServed), "ProxyDHCP/67");
		Watch(ProxyDhcpServer.RunAsyncWithArchitecture(address, 4011, address, Targets, BootFileFor, output, token, OnPxeServed), "ProxyDHCP/4011");
		Watch(TftpServer.RunAsync(address, 69, host.Options.Home, line => host.Log.Write("tftp", line), token, null, OnTftpServed, OpenVirtualFile), "TFTP/69");
		host.Log.Write("pxe", $"PXE services starting on {host.LabIp} (ProxyDHCP 67/4011, TFTP 69), serving {host.Options.Home}.");
	}

	private void Watch(Task task, string name)
	{
		_ = task.ContinueWith(completed =>
		{
			if (!completed.IsFaulted)
				return;

			Available = false;
			UnavailableReason = completed.Exception?.InnerException?.Message ?? "unknown error";
			host.Log.Write("pxe", $"{name} failed: {UnavailableReason}");
		}, TaskContinuationOptions.OnlyOnFaulted);
	}

	private IReadOnlyCollection<byte[]> Targets()
	{
		var targets = new List<byte[]>();

		foreach (var device in host.Devices.Devices)
		{
			if (device.Config is { Kind: "physical", Enabled: true })
				targets.Add(MacAddress.ParseBytes(device.Mac));
		}

		return targets;
	}

	internal string BootFileFor(byte[] mac, bool uefi)
	{
		var device = host.Devices.Find(MacAddress.Format(mac));

		if (device?.Config == null || device.LastInstance == null)
			return null;

		var program = BootProgramFor(device.Config.Platform, uefi);

		if (program != "limine-bios-pxe.bin" && !File.Exists(Path.Combine(device.InstanceFolder, program)))
			return null;

		return $"{Path.GetFileName(device.Folder)}/instance/{program}";
	}

	internal Stream OpenVirtualFile(string path)
	{
		if (path is "limine-bios.sys" or "boot/limine-bios.sys" or "limine/limine-bios.sys" or "boot/limine/limine-bios.sys")
			return OpenBiosStage();

		foreach (var device in host.Devices.Devices)
		{
			var instance = device.LastInstance;

			if (device.Config?.Kind != "physical" || instance == null)
				continue;

			var prefix = $"{Path.GetFileName(device.Folder)}/instance/";

			if (path == prefix + "limine-bios-pxe.bin" && device.Config.Platform != "arm64")
				return OpenBiosProgram();

			if (path == prefix + "limine.conf" && instance.TftpLimineConfig != null)
				return new MemoryStream(System.Text.Encoding.UTF8.GetBytes(instance.TftpLimineConfig), writable: false);
		}

		return null;
	}

	private static Stream OpenBiosProgram()
		=> typeof(PxeService).Assembly.GetManifestResourceStream("Pxe.limine-bios-pxe.bin")
			?? throw new LabException("internal", "The embedded BIOS PXE boot program is missing.");

	private static Stream OpenBiosStage()
		=> typeof(PxeService).Assembly.GetManifestResourceStream("Limine.limine-bios.sys")
			?? throw new LabException("internal", "The embedded Limine BIOS stage is missing.");

	private void OnPxeServed(byte[] mac, string bootFile, int firmwareArchitecture)
	{
		var device = host.Devices.Find(MacAddress.Format(mac));

		if (device == null)
			return;

		host.Log.Write("pxe", $"device {device.Name}: PXE request answered with {bootFile}.");

		if (device.ActiveRun != null)
			host.SendRunEvent(device.ActiveRun, FormatPxeRequestEvent(device.Mac, firmwareArchitecture));
	}

	internal static string FormatPxeRequestEvent(string mac, int firmwareArchitecture)
		=> $"pxe-request mac={mac} arch={firmwareArchitecture}";

	private void OnTftpServed(string file, long bytes)
	{
		var folder = file.Split('/')[0];
		var device = host.Devices.Devices.FirstOrDefault(each => Path.GetFileName(each.Folder) == folder);

		if (device == null)
			return;

		host.Log.Write("tftp", $"device {device.Name}: served {file} ({bytes} bytes).");

		if (device.ActiveRun != null)
			host.SendRunEvent(device.ActiveRun, $"tftp-served file={Path.GetFileName(file)} bytes={bytes}");
	}

	public void Dispose()
	{
		shutdown.Cancel();
		shutdown.Dispose();
	}
}
