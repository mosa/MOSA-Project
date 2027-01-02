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
	private readonly object registryLock = new object();

	internal object SyncRoot => registryLock;

	public DeviceRegistry(LabHome home, LabLog log)
	{
		this.home = home;
		this.log = log;
	}

	public IReadOnlyList<Device> Devices
	{
		get
		{
			lock (registryLock)
				return devices.ToArray();
		}
	}

	public void Scan()
	{
		lock (registryLock)
		{
			devices.Clear();

			foreach (var folder in home.ScanDeviceFolders())
			{
				var device = new Device(folder, registryLock);

				if (!device.Load())
					log.Write("registry", $"device folder {Path.GetFileName(folder)}: {device.ConfigError}");

				devices.Add(device);
			}
		}
	}

	public Device Find(string selector)
	{
		lock (registryLock)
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
	}

	// The owner, if any, is set before the device becomes visible.
	public Device Register(DeviceConfig config, Session owner = null)
	{
		lock (registryLock)
		{
			ArgumentNullException.ThrowIfNull(config);

			var folder = home.DeviceFolder(config.Mac, config.Name);
			Directory.CreateDirectory(folder);
			LabHome.WriteAtomic(Path.Combine(folder, "device.txt"), config.ToText());

			var device = new Device(folder, registryLock);
			device.Load();

			if (owner != null)
				device.TryAcquireLease(owner, out _);

			devices.Add(device);
			return device;
		}
	}

	// Clone (protocol 3.8): the source's configuration and filed image
	// under a new name and MAC. The source's MAC is never inherited.
	// powerDevice is the source's effective switch mapping, which may
	// be keyed to its MAC rather than written in its device.txt.
	public Device Clone(Device source, string name, string mac, string powerDevice)
	{
		lock (registryLock)
		{
			ArgumentNullException.ThrowIfNull(source);

			var sourceConfig = source.Config
				?? throw new LabException("bad-config", source.ConfigError ?? "The device has no usable configuration.");

			if (Find(name) != null)
				throw new LabException("already-registered", $"Device name {name} is already registered.");

			if (mac == null)
			{
				if (sourceConfig.Kind != "virtual-qemu")
					throw new LabException("bad-value", "clone requires mac= (only a kind=virtual-qemu source may omit it).");

				mac = AssignMac();
			}

			if (Find(mac) != null)
				throw new LabException("already-registered", $"MAC {mac} is already registered.");

			var folder = home.DeviceFolder(mac, name);

			if (Directory.Exists(folder))
				throw new LabException("bad-value", $"Folder {Path.GetFileName(folder)} already exists; run cleanup first.");

			try
			{
				Directory.CreateDirectory(folder);

				if (Directory.Exists(source.ImageFolder))
					CopyFolder(source.ImageFolder, Path.Combine(folder, "image"));

				return Register(sourceConfig with { Name = name, Mac = mac, PowerDevice = powerDevice });
			}
			catch
			{
				if (Directory.Exists(folder))
					Directory.Delete(folder, true);

				throw;
			}
		}
	}

	private static void CopyFolder(string source, string destination)
	{
		Directory.CreateDirectory(destination);

		foreach (var file in Directory.EnumerateFiles(source))
			File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));

		foreach (var folder in Directory.EnumerateDirectories(source))
			CopyFolder(folder, Path.Combine(destination, Path.GetFileName(folder)));
	}

	public void Unregister(Device device)
	{
		lock (registryLock)
		{
			ArgumentNullException.ThrowIfNull(device);

			lock (device.LeaseLock)
			{
				// Unregister deletes the device folder: image and run
				// records with it (spec 6.1).
				if (Directory.Exists(device.Folder))
					Directory.Delete(device.Folder, true);

				devices.Remove(device);
				device.Unregistered = true;
			}
		}
	}

	// Removes a device that is not running and that no other session owns.
	public bool TryUnregisterIdle(Device device, Session session = null)
	{
		lock (registryLock)
		{
			lock (device.LeaseLock)
			{
				if (!devices.Contains(device) || device.BusyDetail(session) != null || device.ActiveRun != null || (device.Qemu != null && device.Qemu.IsRunning))
					return false;

				Unregister(device);
				return true;
			}
		}
	}

	public IReadOnlyList<Device> UnregisterCategory(string category, Session session = null)
	{
		lock (registryLock)
		{
			if (category is not ("all" or "virtual" or "qemu" or "physical"))
				throw new LabException("bad-value", $"Unknown unregister category \"{category}\".");

			var removed = new List<Device>();

			foreach (var device in devices.ToArray())
			{
				var matches = category switch
				{
					"all" => true,
					"virtual" => device.Config?.Kind?.StartsWith("virtual-", StringComparison.Ordinal) == true,
					"qemu" => device.Config?.Kind == "virtual-qemu",
					"physical" => device.Config?.Kind == "physical",
					_ => false,
				};

				if (matches && TryUnregisterIdle(device, session))
					removed.Add(device);
			}

			return removed;
		}
	}

	public IReadOnlyList<string> CleanupUnregisteredFolders()
	{
		lock (registryLock)
		{
			var pathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
			var registered = new HashSet<string>(devices.Select(device => Path.GetFullPath(device.Folder)), pathComparer);
			var removed = new List<string>();

			foreach (var folder in home.ScanDeviceFolders().OrderBy(folder => folder, StringComparer.Ordinal))
			{
				if (registered.Contains(Path.GetFullPath(folder)))
					continue;

				Directory.Delete(folder, true);
				removed.Add(folder);
			}

			return removed;
		}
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
		lock (registryLock)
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
	}

	// Retention (spec 4.3): per device, keep the newest keepRuns
	// run folders (folder names sort chronologically), delete the
	// rest. Pruning is logged, never silent.
	public int PruneAllRuns(int keepRuns, bool dryRun)
	{
		lock (registryLock)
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
	}

	public void ReloadChanged()
	{
		lock (registryLock)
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
}
