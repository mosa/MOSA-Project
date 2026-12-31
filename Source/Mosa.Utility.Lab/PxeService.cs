// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;

namespace Mosa.Utility.Lab;

// The lab's PXE face (spec 14): ProxyDHCP on 67 and 4011 and
// TFTP on 69, all on the lab's LAN address, serving the home
// folder itself - the per-device boot file path in the DHCP
// answer steers each client into its own device folder's
// instance/ directory, where staging put the boot program and
// kernel. The per-run limine.conf is served from memory. Started
// lazily: a lab with no physical devices never opens the ports.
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

	// The Limine programs the lab itself supplies, emitted into
	// <home>/pxe at first need. Files already there are the
	// user's and are never overwritten - that is also how the
	// BIOS PXE program (which the repo does not carry) is added:
	// drop limine-bios-pxe.bin into the folder.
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

		if (!File.Exists(Path.Combine(folder, "limine-bios-pxe.bin")))
			host.Log.Write("pxe", "limine-bios-pxe.bin is not in the pxe folder: BIOS PXE devices cannot boot until it is placed there (it ships with the Limine binary release; the repo's Tools/limine does not carry it).");
	}

	// At stage time: the boot programs for the device's arch go
	// into its instance folder beside the kernel; limine.conf is
	// served from memory.
	public void CopyBootPrograms(Device device)
	{
		var pxe = Path.Combine(host.Options.Home, "pxe");

		if (!Directory.Exists(pxe))
			EmitStatics();

		var programs = device.Config?.Arch == "arm64"
			? new[] { "BOOTAA64.EFI" }
			: new[] { "BOOTX64.EFI", "limine-bios-pxe.bin" };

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

		started = true;
		EmitStatics();

		var address = IPAddress.Parse(host.LabIp);
		var token = shutdown.Token;
		var output = (string line) => host.Log.Write("pxe", line);

		Available = true;
		Watch(ProxyDhcpServer.RunAsync(address, 67, address, Targets, BootFileFor, output, token, OnPxeServed), "ProxyDHCP/67");
		Watch(ProxyDhcpServer.RunAsync(address, 4011, address, Targets, BootFileFor, output, token, OnPxeServed), "ProxyDHCP/4011");
		Watch(TftpServer.RunAsync(address, 69, host.Options.Home, line => host.Log.Write("tftp", line), token, null, OnTftpServed, TryGetMemoryFile), "TFTP/69");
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

	private string BootFileFor(byte[] mac, bool uefi)
	{
		var device = host.Devices.Find(MacAddress.Format(mac));

		if (device?.Config == null || device.LastInstance == null)
			return null;

		var program = BootProgramFor(device.Config.Arch, uefi);

		if (!File.Exists(Path.Combine(device.InstanceFolder, program)))
			return null;

		return $"{Path.GetFileName(device.Folder)}/instance/{program}";
	}

	private void OnPxeServed(byte[] mac, string bootFile)
	{
		var device = host.Devices.Find(MacAddress.Format(mac));

		if (device == null)
			return;

		host.Log.Write("pxe", $"device {device.Name}: PXE request answered with {bootFile}.");

		if (device.ActiveRun != null)
			host.SendRunEvent(device.ActiveRun, $"pxe-request mac={device.Mac}");
	}

	private byte[] TryGetMemoryFile(string file)
	{
		const string configurationSuffix = "/instance/limine.conf";
		if (!file.EndsWith(configurationSuffix, StringComparison.Ordinal))
			return null;

		var folder = file[..^configurationSuffix.Length];
		if (folder.Contains('/'))
			return null;

		var device = host.Devices.Devices.FirstOrDefault(each => Path.GetFileName(each.Folder) == folder);
		var configuration = device?.LastInstance?.TftpLimineConfig;
		return configuration == null ? null : System.Text.Encoding.UTF8.GetBytes(configuration);
	}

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
