// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Microsoft.Win32;
using System.Runtime.Versioning;

namespace Mosa.Utility.Lab;

internal sealed record PowerSwitch(string Kind, string UrlOn, string UrlOff, string Name);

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
				result.switches.Add(name, new PowerSwitch(Read(key, "Kind"), Read(key, "UrlOn"), Read(key, "UrlOff"), Read(key, "Name")));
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

	internal bool TryResolve(string mac, out string switchName, out PowerSwitch powerSwitch)
	{
		powerSwitch = null;

		if (!devices.TryGetValue(mac, out switchName))
			return false;

		if (!switches.TryGetValue(switchName, out powerSwitch) || powerSwitch.Kind != "ha-webhook"
			|| string.IsNullOrWhiteSpace(powerSwitch.Name)
			|| !IsWebhookUrl(powerSwitch.UrlOn) || !IsWebhookUrl(powerSwitch.UrlOff))
			throw new LabException("bad-config", $"Power switch {switchName} is missing or invalid in the power registry.");

		return true;
	}

	private static bool IsWebhookUrl(string url)
		=> Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";

	internal bool Contains(string mac) => devices.ContainsKey(mac);

	internal bool Feeds(string mac, string switchName)
		=> devices.TryGetValue(mac, out var assigned) && StringComparer.OrdinalIgnoreCase.Equals(assigned, switchName);

	internal bool IsShared(string switchName)
		=> devices.Values.Count(assigned => StringComparer.OrdinalIgnoreCase.Equals(assigned, switchName)) > 1;
}
