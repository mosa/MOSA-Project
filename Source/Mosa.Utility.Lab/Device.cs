// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

// One device's live state and its serialization point: everything
// that mutates a device passes through this object's lease. The
// serial source, power driver, and QEMU child attach here in later
// increments. Device state is derived from what the device owns,
// never stored separately.
public sealed class Device
{
	private DateTime deviceFileWriteTime;

	private Session leaseHolder;
	private DateTimeOffset leaseLastActivity;
	private bool leaseBySelection;
	private Run activeRun;
	private Session runLeaseHolder;
	private DateTimeOffset runLeaseExpires;
	private DeviceActivity activity;
	private bool activityLapsed;

	internal ITimer PowerOffTimer { get; set; }

	internal long PowerOffVersion { get; set; }

	internal DateTimeOffset? PowerOffDeadline { get; set; }

	internal TimeProvider PowerClock { get; set; } = TimeProvider.System;

	internal Task PowerAction { get; set; } = Task.CompletedTask;

	public string OnDisconnectPolicy { get; internal set; } = "keep";

	public int? OffInSeconds
	{
		get
		{
			lock (LeaseLock)
			{
				return PowerOffDeadline is { } deadline
					? (int)Math.Max(0, Math.Ceiling((deadline - PowerClock.GetUtcNow()).TotalSeconds))
					: null;
			}
		}
	}

	internal object LeaseLock { get; } = new object();
	private readonly object powerLock;

	internal bool Unregistered { get; set; }

	internal Device(string folder, object powerLock = null)
	{
		Folder = folder;
		this.powerLock = powerLock ?? new object();
	}

	public string Folder { get; internal set; }

	public string DeviceFilePath => Path.Combine(Folder, "device.txt");

	public string ImageFolder => Path.Combine(Folder, "image");

	public string InstanceFolder => Path.Combine(Folder, "instance");

	// The most recent staged instance copy, if any this session of
	// the lab staged one.
	public ImageInstance LastInstance { get; internal set; }

	// The live QEMU child for a virtual-qemu device, when running.
	public QemuDevice Qemu { get; internal set; }

	// The device's serial channel (physical devices), created
	// and owned by the host on first need.
	internal ISerialSource SerialSource { get; set; }

	// The last power action the lab itself took on this device
	// (physical power has no readable state; this is reported
	// as the power state, honestly labeled by its source).
	public string LastPowerAction { get; internal set; }

	// Boot parameters appended to the cmdline: line when a run
	// stages. Runtime state only; never written to device.txt.
	public string BootOptions { get; set; }

	// The run currently executing on this device, if any. One run
	// per device at a time (spec 10.2).
	public Run ActiveRun
	{
		get
		{
			lock (LeaseLock)
				return activeRun;
		}
		internal set
		{
			lock (powerLock)
				lock (LeaseLock)
				{
					if (activeRun == value)
						return;

					if (value != null)
					{
						runLeaseHolder = null;
						runLeaseExpires = default;
					}

					activeRun = value;
				}
		}
	}

	internal TimeSpan RunLeaseGracePeriod { get; set; } = TimeSpan.FromSeconds(5);

	internal TimeProvider LeaseClock { get; set; } = TimeProvider.System;

	internal void CompleteRunLease(Run run)
	{
		lock (LeaseLock)
		{
			if (activeRun != run || !run.Finished)
				return;

			// Only actual run completion grants grace; startup failures do not.
			runLeaseHolder = run.Owner;
			runLeaseExpires = LeaseClock.GetUtcNow() + RunLeaseGracePeriod;
		}
	}

	private Session RunLeaseHolder => activeRun?.Owner ?? (LeaseClock.GetUtcNow() < runLeaseExpires ? runLeaseHolder : null);

	// Files an image or Composer package to this device (protocol 4.1), replacing
	// any previous image or package.
	public DeviceImage FileImage(string imagePath, string manifestPath, string suppliedPlatform = null)
		=> ComposerIntegration.FileInto(Folder, imagePath, manifestPath, Config?.Platform, Config?.QemuFirmware, suppliedPlatform);

	public DeviceImage FileKernel(string kernelPath, string suppliedPlatform = null)
		=> ComposerIntegration.FileKernel(Folder, kernelPath, suppliedPlatform);

	// The device's filed image, or null when none is filed (or the
	// filed image is broken, in which case error says why).
	public DeviceImage TryLoadImage(out string error)
	{
		error = null;

		try
		{
			return DeviceImage.Load(Folder);
		}
		catch (LabException exception)
		{
			error = exception.Message;
			return null;
		}
	}

	public DeviceConfig Config { get; private set; }

	// Why the config is not usable (missing or unparsable device.txt);
	// null when the config loaded. A bad edit never deregisters the
	// device and never replaces the previous good config (spec 6.1).
	public string ConfigError { get; private set; }

	public string Name => Config?.Name ?? MacAddress.Normalize(Path.GetFileName(Folder)[..17]);

	public string Mac => Config?.Mac ?? MacAddress.Normalize(Path.GetFileName(Folder)[..17]);

	public bool Load()
	{
		if (!File.Exists(DeviceFilePath))
		{
			ConfigError = "device.txt is missing.";
			return false;
		}

		deviceFileWriteTime = File.GetLastWriteTimeUtc(DeviceFilePath);

		if (!DeviceConfig.TryParse(File.ReadAllText(DeviceFilePath), out var config, out var error))
		{
			ConfigError = error;
			return false;
		}

		Config = config;
		ConfigError = null;
		return true;
	}

	// Replaces the config snapshot and rewrites device.txt
	// atomically (the config command's path).
	public void ApplyConfig(DeviceConfig config)
	{
		ArgumentNullException.ThrowIfNull(config);

		LabHome.WriteAtomic(DeviceFilePath, config.ToText());
		Config = config;
		ConfigError = null;
		deviceFileWriteTime = File.GetLastWriteTimeUtc(DeviceFilePath);
	}

	// Lease state (spec 15.2): alive while the holding session is
	// active or the device is its selected target. An activity-held
	// lease lapses after the inactivity window; a selection-held
	// lease ends when the selection moves or the connection drops.
	public Session LeaseHolder
	{
		get
		{
			lock (LeaseLock)
				return RunLeaseHolder ?? (IsLeased ? leaseHolder : null);
		}
	}

	public bool IsLeased
	{
		get
		{
			lock (LeaseLock)
			{
				if (!PowerAction.IsCompleted || ActiveRun != null || RunLeaseHolder != null)
					return true;

				if (leaseHolder == null)
					return false;

				if (!leaseBySelection && DateTimeOffset.Now - leaseLastActivity > LeaseWindow)
				{
					// Remembered so the same session re-acquiring cannot revive its activity.
					if (activity?.Owner == leaseHolder)
						activityLapsed = true;

					leaseHolder = null;
					return false;
				}

				return true;
			}
		}
	}

	// The activity set by the session holding this device, or null.
	public DeviceActivity Activity
	{
		get
		{
			lock (LeaseLock)
				return activity != null && !HasActivityLapsed() ? activity : null;
		}
	}

	internal void SetActivity(DeviceActivity value)
	{
		lock (LeaseLock)
		{
			activity = value;
			activityLapsed = false;
		}
	}

	// Removes the activity, optionally only when owned by the given session.
	internal DeviceActivity TakeActivity(Session owner = null)
	{
		lock (LeaseLock)
		{
			if (activity == null || (owner != null && activity.Owner != owner))
				return null;

			var taken = activity;
			activity = null;
			return taken;
		}
	}

	internal DeviceActivity TakeLapsedActivity()
	{
		lock (LeaseLock)
			return activity != null && HasActivityLapsed() ? TakeActivity() : null;
	}

	// LeaseHolder goes first: evaluating it is what observes an inactivity lapse.
	private bool HasActivityLapsed() => LeaseHolder != activity.Owner || activityLapsed;

	// Set by the host from lab.txt; one minute until then.
	internal TimeSpan LeaseWindow { get; set; } = TimeSpan.FromMinutes(1);

	public bool TryAcquireLease(Session holder, bool bySelection, out string busyDetail)
	{
		lock (powerLock)
			lock (LeaseLock)
			{
				busyDetail = null;

				if (Unregistered)
				{
					busyDetail = $"device {Name} is no longer registered.";
					return false;
				}

				if (!PowerAction.IsCompleted)
				{
					busyDetail = $"device {Name} is shutting down.";
					return false;
				}

				var runHolder = RunLeaseHolder;

				if (runHolder != null && runHolder != holder)
				{
					busyDetail = ActiveRun is { } run
						? $"device {Name} is running run {run.Id}."
						: $"device {Name} is busy; its run completion grace lapses at {runLeaseExpires:HH:mm:ss}.";
					return false;
				}

				if (IsLeased && leaseHolder != holder && runHolder != holder)
				{
					busyDetail = leaseBySelection
						? $"device {Name} is held by another session's selection."
						: $"device {Name} is busy; its lease lapses at {leaseLastActivity + LeaseWindow:HH:mm:ss}.";
					return false;
				}

				leaseHolder = holder;
				leaseBySelection = bySelection;
				leaseLastActivity = DateTimeOffset.Now;
				return true;
			}
	}

	public void TouchLease(Session holder)
	{
		lock (LeaseLock)
		{
			if (leaseHolder == holder)
				leaseLastActivity = DateTimeOffset.Now;
		}
	}

	public void ReleaseLease(Session holder)
	{
		lock (LeaseLock)
		{
			if (leaseHolder == holder)
				leaseHolder = null;
		}
	}

	// Releases only a selection-held lease (the selection moved);
	// an activity-held lease survives reselection.
	public void ReleaseSelectionLease(Session holder)
	{
		lock (LeaseLock)
		{
			if (leaseHolder == holder && leaseBySelection)
				leaseHolder = null;
		}
	}

	// Re-reads device.txt when it changed on disk. A bad edit keeps
	// the previous config and reports the error; a good edit takes
	// effect for the next run, never mid-run (spec 6.1).
	public bool ReloadIfChanged(out string error)
	{
		error = null;

		if (!File.Exists(DeviceFilePath))
			return false;

		if (File.GetLastWriteTimeUtc(DeviceFilePath) == deviceFileWriteTime)
			return false;

		if (!DeviceConfig.TryParse(File.ReadAllText(DeviceFilePath), out var config, out error))
			return false;

		deviceFileWriteTime = File.GetLastWriteTimeUtc(DeviceFilePath);
		Config = config;
		ConfigError = null;
		return true;
	}
}
