// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

// Scans the home root (the MAC-prefix folder rule), loads devices,
// and executes register/unregister. The home directory is the
// registry; this class is its reader.
public sealed class DeviceRegistry
{
	private readonly LabHome home;
	private readonly LabLog log;
	private readonly List<Device> devices = new List<Device>();

	public DeviceRegistry(LabHome home, LabLog log)
	{
		this.home = home;
		this.log = log;
	}

	public IReadOnlyList<Device> Devices => devices;

	public void Scan()
	{
		devices.Clear();

		foreach (var folder in home.ScanDeviceFolders())
		{
			var device = new Device(folder);

			if (!device.Load())
				log.Write("registry", $"device folder {Path.GetFileName(folder)}: {device.ConfigError}");

			devices.Add(device);
		}
	}

	public Device Find(string selector)
	{
		if (selector == null)
			return null;

		var mac = MacAddress.Normalize(selector);

		foreach (var device in devices)
		{
			if (device.Name == selector || (mac != null && device.Mac == mac))
				return device;
		}

		return null;
	}

	public Device Register(DeviceConfig config)
	{
		ArgumentNullException.ThrowIfNull(config);

		var folder = home.DeviceFolder(config.Mac, config.Name);
		Directory.CreateDirectory(folder);
		LabHome.WriteAtomic(Path.Combine(folder, "device.txt"), config.ToText());

		var device = new Device(folder);
		device.Load();
		devices.Add(device);
		return device;
	}

	public void Unregister(Device device)
	{
		ArgumentNullException.ThrowIfNull(device);

		// Unregister deletes the device folder: image and run
		// records with it (spec 6.1).
		if (Directory.Exists(device.Folder))
			Directory.Delete(device.Folder, true);

		devices.Remove(device);
	}

	// Lab-assigned MACs for virtual registrations that arrive
	// without one: unused addresses from the QEMU 52:54:00 block.
	public string AssignMac()
	{
		for (var i = 1; i < 65536; i++)
		{
			var mac = $"52-54-00-aa-{i >> 8:x2}-{i & 0xff:x2}";

			if (Find(mac) == null)
				return mac;
		}

		throw new LabException("no-mac-available", "No free MAC address remains in the 52-54-00 block.");
	}

	// The folder suffix follows name= (device.txt is the truth);
	// the rename happens only while the device is idle — never
	// mid-run (spec 6.1). No runs exist yet in this build, so idle
	// is the only state; the run check lands with runs.
	public void RenameFolderIfIdle(Device device)
	{
		if (device.Config == null)
			return;

		var desired = home.DeviceFolder(device.Mac, device.Config.Name);

		if (desired == device.Folder || Directory.Exists(desired))
			return;

		Directory.Move(device.Folder, desired);
		device.Folder = desired;
		log.Write("registry", $"device folder renamed to {Path.GetFileName(desired)} to match name={device.Config.Name}.");
	}

	// Retention (spec 4.3): per device, keep the newest keepRuns
	// run folders (folder names sort chronologically), delete the
	// rest. Pruning is logged, never silent.
	public int PruneAllRuns(int keepRuns, bool dryRun)
	{
		var pruned = 0;

		foreach (var device in devices)
		{
			var runsFolder = Path.Combine(device.Folder, "runs");

			if (!Directory.Exists(runsFolder))
				continue;

			var runs = Directory.EnumerateDirectories(runsFolder)
				.OrderByDescending(folder => folder, StringComparer.Ordinal)
				.Skip(keepRuns);

			foreach (var run in runs)
			{
				if (!dryRun)
					Directory.Delete(run, true);

				log.Write("registry", $"pruned run {Path.GetFileName(run)} of device {device.Name} (keep-runs {keepRuns}).");
				pruned++;
			}
		}

		return pruned;
	}

	public void ReloadChanged()
	{
		foreach (var device in devices)
		{
			if (device.ReloadIfChanged(out var error))
				log.Write("registry", $"device {device.Name}: device.txt reloaded.");
			else if (error != null)
				log.Write("registry", $"device {device.Name}: bad device.txt edit kept previous config: {error}");
		}
	}
}
