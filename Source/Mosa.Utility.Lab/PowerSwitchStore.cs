// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

internal sealed record PowerSwitch(string Kind, string UrlOn, string UrlOff, string Name, string Address = null, string TokenOn = null, string TokenOff = null, int? Relay = null);

internal sealed class PowerSwitchStore
{
	private static readonly HashSet<string> AllFields = new HashSet<string>(StringComparer.Ordinal)
	{
		"kind", "address", "token-on", "token-off", "relay", "url-on", "url-off", "payload-name",
	};

	private readonly LabHome home;
	private readonly LabLog log;
	private readonly string folder;
	private readonly object gate = new object();
	private Dictionary<string, Entry> entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);

	internal PowerSwitchStore(LabHome home, LabLog log)
	{
		this.home = home ?? throw new ArgumentNullException(nameof(home));
		this.log = log ?? throw new ArgumentNullException(nameof(log));
		folder = Path.Combine(home.Root, "switches");
		Directory.CreateDirectory(folder);

		lock (gate)
			RefreshIndex();
	}

	internal IReadOnlyList<string> Names
	{
		get
		{
			lock (gate)
			{
				RefreshIndex();
				return entries.Values
					.Select(entry => entry.Name)
					.OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
					.ThenBy(name => name, StringComparer.Ordinal)
					.ToArray();
			}
		}
	}

	internal bool TryGet(string name, out PowerSwitch powerSwitch)
	{
		lock (gate)
		{
			RefreshIndex();
			powerSwitch = null;

			if (!TryFind(name, out var entry))
				return false;

			if (entry.Error != null)
				throw BadConfig(entry.Name, entry.Error);

			powerSwitch = entry.PowerSwitch;
			return true;
		}
	}

	internal IReadOnlyDictionary<string, string> GetDefinitionFields(string name)
	{
		lock (gate)
		{
			if (!TryGet(name, out _))
				throw new LabException("unknown-switch", $"Power switch {name} is not defined.");

			TryFind(name, out var entry);
			return new Dictionary<string, string>(entry.Fields, StringComparer.Ordinal);
		}
	}

	// Returns false only when ifMissing is set and a definition already exists.
	internal bool Register(string name, IReadOnlyDictionary<string, string> fields, bool ifMissing = false)
	{
		ValidateName(name);
		ArgumentNullException.ThrowIfNull(fields);

		lock (gate)
		{
			RefreshIndex();

			var exists = TryFind(name, out var existing);

			if (ifMissing && exists)
				return false;

			var normalized = NormalizeFields(fields);
			ParseDefinition(name, normalized);
			Write(exists ? existing.Name : name, normalized);
			entries.Remove(name);
			RefreshIndex();
			return true;
		}
	}

	internal void Update(string name, IReadOnlyDictionary<string, string> fields)
	{
		ValidateName(name);
		ArgumentNullException.ThrowIfNull(fields);

		lock (gate)
		{
			RefreshIndex();

			if (!TryFind(name, out var entry))
				throw new LabException("unknown-switch", $"Power switch {name} is not defined.");

			if (entry.Error != null)
				throw BadConfig(entry.Name, entry.Error);

			var updated = new Dictionary<string, string>(entry.Fields, StringComparer.Ordinal);

			foreach (var pair in NormalizeFields(fields))
				updated[pair.Key] = pair.Value;

			ParseDefinition(entry.Name, updated);
			Write(entry.Name, updated);
			entries.Remove(entry.Name);
			RefreshIndex();
		}
	}

	internal bool Remove(string name)
	{
		ValidateName(name);

		lock (gate)
		{
			RefreshIndex();

			if (!TryFind(name, out var entry))
				return false;

			LabHome.Retry(() => File.Delete(entry.Path));
			RefreshIndex();
			return true;
		}
	}

	private void RefreshIndex()
	{
		var files = Directory.EnumerateFiles(folder)
			.Where(path => StringComparer.OrdinalIgnoreCase.Equals(Path.GetExtension(path), ".txt"))
			.Select(path => new FileInfo(path))
			.GroupBy(file => Path.GetFileNameWithoutExtension(file.Name), StringComparer.OrdinalIgnoreCase);
		var refreshed = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);

		foreach (var group in files)
		{
			var name = group.Key;

			if (!IsSafeName(name))
			{
				LogInvalid(name, "the filename is not a safe power-switch name");
				continue;
			}

			var paths = group.OrderBy(file => file.FullName, StringComparer.Ordinal).ToArray();
			var signature = string.Join("|", paths.Select(file => file.FullName + ":" + file.LastWriteTimeUtc.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)));

			if (entries.TryGetValue(name, out var prior) && prior.Signature == signature)
			{
				refreshed.Add(name, prior);
				continue;
			}

			if (paths.Length > 1)
			{
				var duplicate = new Entry(name, paths[0].FullName, signature, null, null, "multiple files differ only by name casing");
				refreshed.Add(name, duplicate);
				LogInvalid(name, duplicate.Error);
				continue;
			}

			refreshed.Add(name, LoadEntry(name, paths[0], signature));
		}

		entries = refreshed;
	}

	private Entry LoadEntry(string name, FileInfo file, string signature)
	{
		try
		{
			var text = File.ReadAllText(file.FullName);

			if (!KeyValues.TryParse(text, out var fields, out _))
				throw new FormatException("malformed or duplicate key=value data.");

			foreach (var key in fields.Keys)
			{
				if (!AllFields.Contains(key))
					throw new FormatException($"unknown field '{key}'.");
			}

			ValidateDefinition(name, fields, true);
			return new Entry(name, file.FullName, signature, CreatePowerSwitch(name, fields), fields, null);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FormatException or LabException or ArgumentException)
		{
			var invalid = new Entry(name, file.FullName, signature, null, null, exception.Message);
			LogInvalid(name, invalid.Error);
			return invalid;
		}
	}

	private bool TryFind(string name, out Entry entry)
	{
		entry = null;

		if (!IsSafeName(name))
			return false;

		return entries.TryGetValue(name, out entry);
	}

	private void Write(string name, Dictionary<string, string> fields)
	{
		LabHome.WriteAtomic(Path.Combine(folder, name + ".txt"), KeyValues.Format(fields.OrderBy(pair => FieldOrder(pair.Key))
			.ThenBy(pair => pair.Key, StringComparer.Ordinal)));
	}

	private void LogInvalid(string name, string error)
		=> log.Write("power-switch", $"Invalid definition {name}: {error}");

	internal static PowerSwitch ParseDefinition(string name, IReadOnlyDictionary<string, string> fields)
	{
		ValidateName(name);
		ArgumentNullException.ThrowIfNull(fields);

		var normalized = NormalizeFields(fields);
		ValidateDefinition(name, normalized, false);
		return CreatePowerSwitch(name, normalized);
	}

	internal static bool IsValid(PowerSwitch powerSwitch)
	{
		if (string.IsNullOrWhiteSpace(powerSwitch.Name))
			return false;

		return powerSwitch.Kind switch
		{
			"generic-webhook" => IsWebhookUrl(powerSwitch.UrlOn) && IsWebhookUrl(powerSwitch.UrlOff),
			"ha-webhook" => SwitchPowerHardware.IsAddress(powerSwitch.Address, false)
				&& !string.IsNullOrWhiteSpace(powerSwitch.TokenOn) && !string.IsNullOrWhiteSpace(powerSwitch.TokenOff),
			"shelly-gen1" or "shelly-gen2" => SwitchPowerHardware.IsAddress(powerSwitch.Address, true) && powerSwitch.Relay.GetValueOrDefault() >= 0,
			"tasmota" => SwitchPowerHardware.IsAddress(powerSwitch.Address, true) && powerSwitch.Relay.GetValueOrDefault(1) >= 1,
			_ => false,
		};
	}

	private static Dictionary<string, string> NormalizeFields(IReadOnlyDictionary<string, string> fields)
	{
		var normalized = new Dictionary<string, string>(StringComparer.Ordinal);

		foreach (var pair in fields)
		{
			if (!AllFields.Contains(pair.Key))
				throw new LabException("unknown-key", $"Unknown power-switch field '{pair.Key}'.");

			if (!normalized.TryAdd(pair.Key, pair.Value?.Trim() ?? string.Empty))
				throw new LabException("bad-value", $"Power-switch field '{pair.Key}' is specified more than once.");
		}

		return normalized;
	}

	private static void ValidateDefinition(string name, Dictionary<string, string> fields, bool stored)
	{
		var kind = fields.TryGetValue("kind", out var value) ? value : null;
		var allowed = kind switch
		{
			"ha-webhook" => new[] { "kind", "address", "token-on", "token-off", "payload-name" },
			"shelly-gen1" or "shelly-gen2" => new[] { "kind", "address", "relay" },
			"tasmota" => new[] { "kind", "address", "relay" },
			"generic-webhook" => new[] { "kind", "url-on", "url-off" },
			_ => Array.Empty<string>(),
		};

		if (allowed.Length == 0)
			InvalidDefinition(stored, name, $"unknown or missing kind '{kind}'.");

		foreach (var field in fields.Keys)
		{
			if (!allowed.Contains(field, StringComparer.Ordinal))
				InvalidDefinition(stored, name, $"field '{field}' is not valid for kind '{kind}'.");
		}

		var address = fields.TryGetValue("address", out var addressValue) ? addressValue : null;
		var tokenOn = fields.TryGetValue("token-on", out var tokenOnValue) ? tokenOnValue : null;
		var tokenOff = fields.TryGetValue("token-off", out var tokenOffValue) ? tokenOffValue : null;
		var urlOn = fields.TryGetValue("url-on", out var urlOnValue) ? urlOnValue : null;
		var urlOff = fields.TryGetValue("url-off", out var urlOffValue) ? urlOffValue : null;
		var payloadName = fields.TryGetValue("payload-name", out var payloadValue) ? payloadValue : name;
		int? relay = null;

		if (fields.TryGetValue("relay", out var relayValue))
		{
			if (!int.TryParse(relayValue, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var parsedRelay))
				InvalidDefinition(stored, name, "relay must be an integer.");

			relay = parsedRelay;
		}

		if (kind == "ha-webhook" && (!SwitchPowerHardware.IsAddress(address, false) || string.IsNullOrWhiteSpace(tokenOn) || string.IsNullOrWhiteSpace(tokenOff) || string.IsNullOrWhiteSpace(payloadName)))
			InvalidDefinition(stored, name, "ha-webhook requires a valid address, both tokens, and a non-empty payload name.");

		if ((kind == "shelly-gen1" || kind == "shelly-gen2") && (!SwitchPowerHardware.IsAddress(address, true) || relay.GetValueOrDefault() < 0))
			InvalidDefinition(stored, name, "Shelly switches require a valid address and a non-negative relay.");

		if (kind == "tasmota" && (!SwitchPowerHardware.IsAddress(address, true) || relay.GetValueOrDefault(1) < 1))
			InvalidDefinition(stored, name, "Tasmota switches require a valid address and a positive relay.");

		if (kind == "generic-webhook" && (!IsWebhookUrl(urlOn) || !IsWebhookUrl(urlOff)))
			InvalidDefinition(stored, name, "generic-webhook requires valid HTTP or HTTPS on and off URLs.");
	}

	private static PowerSwitch CreatePowerSwitch(string name, Dictionary<string, string> fields)
	{
		fields.TryGetValue("address", out var address);
		fields.TryGetValue("token-on", out var tokenOn);
		fields.TryGetValue("token-off", out var tokenOff);
		fields.TryGetValue("url-on", out var urlOn);
		fields.TryGetValue("url-off", out var urlOff);
		fields.TryGetValue("relay", out var relayText);
		fields.TryGetValue("payload-name", out var payloadName);
		int? relay = relayText == null ? null : int.Parse(relayText, System.Globalization.CultureInfo.InvariantCulture);
		return new PowerSwitch(fields["kind"], urlOn, urlOff, payloadName ?? name, address, tokenOn, tokenOff, relay);
	}

	private static bool IsWebhookUrl(string url)
		=> Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

	private static void InvalidDefinition(bool stored, string name, string error)
	{
		if (stored)
			throw new LabException("bad-config", $"Power switch {name} {error}");

		throw new LabException("bad-value", $"Power switch {name} {error}");
	}

	private static LabException BadConfig(string name, string error)
		=> new LabException("bad-config", $"Power switch {name} is invalid: {error}");

	private static void ValidateName(string name)
	{
		if (!IsSafeName(name))
			throw new LabException("bad-value", $"Invalid power-switch name '{name}'.");
	}

	private static bool IsSafeName(string name)
	{
		if (string.IsNullOrWhiteSpace(name) || name is "." or ".." || name.Trim() != name || name.EndsWith(".", StringComparison.Ordinal))
			return false;

		if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.IndexOfAny(new[] { '<', '>', ':', '"', '|', '?', '*' }) >= 0 || name.Any(char.IsControl) || name.Contains('/') || name.Contains('\\'))
			return false;

		var deviceName = name.Split('.')[0];
		return !new[] { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" }
			.Contains(deviceName, StringComparer.OrdinalIgnoreCase);
	}

	private static int FieldOrder(string field)
		=> field switch
		{
			"kind" => 0,
			"address" => 1,
			"token-on" => 2,
			"token-off" => 3,
			"relay" => 4,
			"url-on" => 5,
			"url-off" => 6,
			"payload-name" => 7,
			_ => int.MaxValue,
		};

	private sealed record Entry(string Name, string Path, string Signature, PowerSwitch PowerSwitch, Dictionary<string, string> Fields, string Error);
}
