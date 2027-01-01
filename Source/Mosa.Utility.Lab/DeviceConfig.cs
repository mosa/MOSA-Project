// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

// The parsed device.txt (spec 6.2). Parsing never throws at the
// lab: errors come back as data so the registry can keep the
// previous config and log the bad edit. Unknown keys are ignored
// by the lab but preserved, so a lab rewrite never loses them.
public sealed record DeviceConfig
{
	public string Name { get; init; }

	public string Mac { get; init; }

	public string Kind { get; init; }

	public string Platform { get; init; }

	public string Generation { get; init; }

	public bool Enabled { get; init; } = true;

	public string Power { get; init; }

	public double? PowerOffAfter { get; init; } = 600;

	public string PowerDevice { get; init; }

	public bool PowerShared { get; init; }

	public bool PowerSharedDeclared { get; init; }

	public string PowerWebhookOn { get; init; }

	public string PowerWebhookOff { get; init; }

	public string PowerAddress { get; init; }

	public string PowerTokenOn { get; init; }

	public string PowerTokenOff { get; init; }

	public int? PowerRelay { get; init; }

	public bool Wol { get; init; }

	public string Serial { get; init; }

	public string SerialKind { get; init; }

	public string QemuExe { get; init; }

	public string QemuMachine { get; init; }

	public string QemuCpu { get; init; }

	public string QemuSmp { get; init; }

	public string QemuMemory { get; init; }

	public string QemuNic { get; init; }

	public string QemuFirmware { get; init; }

	public string QemuFirmwareFile { get; init; }

	public string QemuBoot { get; init; }

	public string QemuAppend { get; init; }

	public string QemuGdb { get; init; }

	public string QemuDisplay { get; init; }

	public string QemuExtra { get; init; }

	public IReadOnlyDictionary<string, string> Extra { get; init; } = new Dictionary<string, string>();

	internal static readonly HashSet<string> KnownKeys = new HashSet<string>(StringComparer.Ordinal)
	{
		"name", "mac", "kind", "platform", "generation", "enabled",
		"power", "power-off-after", "power-device", "power-shared", "power-webhook-on", "power-webhook-off",
		"power-address", "power-token-on", "power-token-off", "power-relay", "wol",
		"serial", "serial-kind",
		"qemu-exe", "qemu-machine", "qemu-cpu", "qemu-smp", "qemu-memory",
		"qemu-nic", "qemu-firmware", "qemu-firmware-file", "qemu-gdb", "qemu-display", "qemu-extra",
		"qemu-boot", "qemu-append",
	};

	// The protocol's enum constraints (3.1): kind and platform
	// carry closed value sets. Returns the problem, or null
	// when the value is acceptable (an absent value is the
	// caller's own concern).
	internal static string ValidateValue(string key, string value)
	{
		if (value == null)
			return null;

		return key switch
		{
			"kind" when value is not ("physical" or "virtual-qemu") => $"kind must be physical or virtual-qemu, got \"{value}\".",
			"platform" when value is not ("x86" or "x64" or "arm32" or "arm64") => $"platform must be x86, x64, arm32, or arm64, got \"{value}\".",
			"power-off-after" when !TryPowerOffSeconds(value, out _) => "power-off-after must be nonnegative seconds, no greater than 2147483647, or none.",
			_ => null,
		};
	}

	internal static bool TryPowerOffSeconds(string text, out double? seconds)
	{
		seconds = null;

		if (text == "none")
			return true;

		if (!double.TryParse(text, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var value)
			|| !double.IsFinite(value) || value < 0 || value > int.MaxValue)
			return false;

		seconds = value;
		return true;
	}

	public static bool TryParse(string text, out DeviceConfig config, out string error)
	{
		config = null;

		if (!KeyValues.TryParse(text, out var values, out error))
			return false;

		if (!values.ContainsKey("platform") && values.TryGetValue("arch", out var legacyPlatform))
			values["platform"] = legacyPlatform;

		values.Remove("arch");

		if (!values.TryGetValue("mac", out var macText) || MacAddress.Normalize(macText) == null)
		{
			error = "device.txt: a valid mac= is required.";
			return false;
		}

		if (!TryBool(values, "enabled", true, out var enabled, out error) ||
			!TryBool(values, "power-shared", false, out var powerShared, out error) ||
			!TryBool(values, "wol", false, out var wol, out error))
			return false;

		int? powerRelay = null;

		if (values.TryGetValue("power-relay", out var relayText))
		{
			if (!int.TryParse(relayText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var relay) || relay < 0)
			{
				error = "device.txt: power-relay= must be a non-negative integer.";
				return false;
			}

			powerRelay = relay;
		}

		var kindError = ValidateValue("kind", values.TryGetValue("kind", out var kindValue) ? kindValue : null);
		var platformError = ValidateValue("platform", values.TryGetValue("platform", out var platformValue) ? platformValue : null);
		double? powerOffAfter = 600;

		if (values.TryGetValue("power-off-after", out var powerOffText) && !TryPowerOffSeconds(powerOffText, out powerOffAfter))
		{
			error = "device.txt: " + ValidateValue("power-off-after", powerOffText);
			return false;
		}

		if (kindError != null || platformError != null)
		{
			error = "device.txt: " + (kindError ?? platformError);
			return false;
		}

		string Get(string key) => values.TryGetValue(key, out var value) ? value : null;

		var extra = new Dictionary<string, string>(StringComparer.Ordinal);

		foreach (var pair in values)
		{
			if (!KnownKeys.Contains(pair.Key))
				extra[pair.Key] = pair.Value;
		}

		config = new DeviceConfig
		{
			Name = Get("name"),
			Mac = MacAddress.Normalize(macText),
			Kind = Get("kind"),
			Platform = Get("platform"),
			Generation = Get("generation"),
			Enabled = enabled,
			Power = Get("power"),
			PowerOffAfter = powerOffAfter,
			PowerDevice = Get("power-device"),
			PowerWebhookOn = Get("power-webhook-on"),
			PowerWebhookOff = Get("power-webhook-off"),
			PowerAddress = Get("power-address"),
			PowerTokenOn = Get("power-token-on"),
			PowerTokenOff = Get("power-token-off"),
			PowerRelay = powerRelay,
			PowerShared = powerShared,
			PowerSharedDeclared = values.ContainsKey("power-shared"),
			Wol = wol,
			Serial = Get("serial"),
			SerialKind = Get("serial-kind"),
			QemuExe = Get("qemu-exe"),
			QemuMachine = Get("qemu-machine"),
			QemuCpu = Get("qemu-cpu"),
			QemuSmp = Get("qemu-smp"),
			QemuMemory = Get("qemu-memory"),
			QemuNic = Get("qemu-nic"),
			QemuFirmware = Get("qemu-firmware"),
			QemuFirmwareFile = Get("qemu-firmware-file"),
			QemuBoot = Get("qemu-boot"),
			QemuAppend = Get("qemu-append"),
			QemuGdb = Get("qemu-gdb"),
			QemuDisplay = Get("qemu-display"),
			QemuExtra = Get("qemu-extra"),
			Extra = extra,
		};

		return true;
	}

	static bool TryBool(Dictionary<string, string> values, string key, bool fallback, out bool result, out string error)
	{
		result = fallback;
		error = null;

		if (!values.TryGetValue(key, out var text))
			return true;

		if (bool.TryParse(text, out result))
			return true;

		error = $"device.txt: {key}= must be true or false, got \"{text}\".";
		return false;
	}

	public string ToText()
	{
		var values = new List<KeyValuePair<string, string>>();

		void Add(string key, string value)
		{
			if (value != null)
				values.Add(new KeyValuePair<string, string>(key, value));
		}

		Add("name", Name);
		Add("mac", Mac);
		Add("kind", Kind);
		Add("platform", Platform);
		Add("generation", Generation);
		Add("enabled", Enabled ? "true" : "false");
		Add("power", Power);
		Add("power-off-after", PowerOffAfter?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none");
		Add("power-device", PowerDevice);
		Add("power-webhook-on", PowerWebhookOn);
		Add("power-webhook-off", PowerWebhookOff);
		Add("power-address", PowerAddress);
		Add("power-token-on", PowerTokenOn);
		Add("power-token-off", PowerTokenOff);
		Add("power-relay", PowerRelay?.ToString(System.Globalization.CultureInfo.InvariantCulture));

		if (PowerSharedDeclared || PowerShared)
			Add("power-shared", PowerShared ? "true" : "false");

		Add("wol", Wol ? "true" : "false");
		Add("serial", Serial);
		Add("serial-kind", SerialKind);
		Add("qemu-exe", QemuExe);
		Add("qemu-machine", QemuMachine);
		Add("qemu-cpu", QemuCpu);
		Add("qemu-smp", QemuSmp);
		Add("qemu-memory", QemuMemory);
		Add("qemu-nic", QemuNic);
		Add("qemu-firmware", QemuFirmware);
		Add("qemu-firmware-file", QemuFirmwareFile);
		Add("qemu-boot", QemuBoot);
		Add("qemu-append", QemuAppend);
		Add("qemu-gdb", QemuGdb);
		Add("qemu-display", QemuDisplay);
		Add("qemu-extra", QemuExtra);

		foreach (var pair in Extra)
			values.Add(pair);

		return KeyValues.Format(values);
	}
}
