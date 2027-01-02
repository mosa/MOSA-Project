// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Mosa.Utility.Lab;

internal sealed record PowerSwitch(string Kind, string UrlOn, string UrlOff, string Name, string Address = null, string TokenOn = null, string TokenOff = null, int? Relay = null);

internal sealed class PowerSwitchRegistry
{
	private readonly Dictionary<string, string> devices = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
	private readonly Dictionary<string, PowerSwitch> switches = new Dictionary<string, PowerSwitch>(StringComparer.OrdinalIgnoreCase);

	internal static PowerSwitchRegistry Load()
	{
		if (!OperatingSystem.IsWindows())
			return new PowerSwitchRegistry();

		using var root = Registry.CurrentUser.OpenSubKey(@"Software\MOSA\Lab");

		return Load(root);
	}

	[SupportedOSPlatform("windows")]
	internal static PowerSwitchRegistry Load(RegistryKey root)
	{
		var result = new PowerSwitchRegistry();

		using (var keys = root?.OpenSubKey("PowerSwitches"))
		{
			foreach (var name in keys?.GetSubKeyNames() ?? Array.Empty<string>())
			{
				using var key = keys.OpenSubKey(name);
				var relayValue = key?.GetValue("Relay", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
				int? relay = null;

				if (relayValue != null)
				{
					if (!int.TryParse(Convert.ToString(relayValue, System.Globalization.CultureInfo.InvariantCulture), out var parsed))
						throw new LabException("bad-config", $"Power switch {name} has an invalid relay.");

					relay = parsed;
				}

				result.switches.Add(name, new PowerSwitch(Read(key, "Kind"), Read(key, "UrlOn"), Read(key, "UrlOff"), Read(key, "Name"), Read(key, "Address"), Read(key, "TokenOn"), Read(key, "TokenOff"), relay));
			}
		}

		using (var keys = root?.OpenSubKey("Devices"))
		{
			foreach (var name in keys?.GetSubKeyNames() ?? Array.Empty<string>())
			{
				using var key = keys.OpenSubKey(name);
				var mac = MacAddress.Normalize(name);
				var switchName = Read(key, "PowerSwitch");

				if (mac == null || string.IsNullOrWhiteSpace(switchName) || !result.devices.TryAdd(mac, switchName))
					throw new LabException("bad-config", $"Invalid or duplicate power registry device entry: {name}.");
			}
		}

		return result;
	}

	[SupportedOSPlatform("windows")]
	private static string Read(RegistryKey key, string name)
		=> key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;

	internal IEnumerable<string> Names => switches.Keys.ToArray();

	internal string Association(string mac) => devices.GetValueOrDefault(mac);

	internal void ForgetAssociation(string mac) => devices.Remove(mac);

	internal bool TryGet(string name, out PowerSwitch powerSwitch)
	{
		if (!switches.TryGetValue(name, out powerSwitch))
			return false;

		if (!Valid(powerSwitch))
			throw new LabException("bad-config", $"Power switch {name} is invalid in the power registry.");

		return true;
	}

	internal void Remove(string name)
	{
		switches.Remove(name);

		foreach (var mac in devices.Where(pair => StringComparer.OrdinalIgnoreCase.Equals(pair.Value, name)).Select(pair => pair.Key).ToArray())
			devices.Remove(mac);
	}

	internal bool TryResolve(string mac, out string switchName, out PowerSwitch powerSwitch)
	{
		powerSwitch = null;

		if (!devices.TryGetValue(mac, out switchName))
			return false;

		if (!switches.TryGetValue(switchName, out powerSwitch) || !Valid(powerSwitch))
			throw new LabException("bad-config", $"Power switch {switchName} is missing or invalid in the power registry.");

		return true;
	}

	internal static bool Valid(PowerSwitch powerSwitch)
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

	private static bool IsWebhookUrl(string url)
		=> Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";

	internal bool Contains(string mac) => devices.ContainsKey(mac);

	internal bool Feeds(string mac, string switchName)
		=> devices.TryGetValue(mac, out var assigned) && StringComparer.OrdinalIgnoreCase.Equals(assigned, switchName);

	internal bool IsShared(string switchName)
		=> devices.Values.Count(assigned => StringComparer.OrdinalIgnoreCase.Equals(assigned, switchName)) > 1;
}
