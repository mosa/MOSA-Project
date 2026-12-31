// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;

namespace Mosa.Utility.Lab;

// Physical power methods and shared-switch coordination (spec 6.3).
internal static class PowerDriver
{
	private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };

	public static bool Has(Device device, string method)
	{
		var power = device.Config?.Power;

		if (string.IsNullOrEmpty(power))
			return method == "wol" && device.Config?.Wol == true;

		foreach (var token in power.Split('+'))
		{
			if (token.Trim() == method)
				return true;
		}

		return false;
	}

	public static void On(LabHost host, Device device)
	{
		lock (host.Devices.SyncRoot)
		{
			if (Has(device, "plug") || Has(device, "ha-webhook"))
				CheckSharedSwitch(host, device);

			OnCore(host, device);
		}
	}

	private static void OnCore(LabHost host, Device device)
	{
		// Each configured method is its own channel: one
		// failing (an unreachable webhook, a blocked broadcast)
		// must not stop the other from trying. The action fails
		// only when every configured method failed.
		var methods = new List<string>();
		var failures = new List<string>();

		if (Has(device, "wol"))
		{
			try
			{
				WakeOnLan.Send(device.Mac);
				methods.Add("wol");
			}
			catch (Exception exception)
			{
				failures.Add($"wol: {exception.Message}");
			}
		}

		if (Has(device, "plug"))
		{
			try
			{
				Webhook(host, device, "on", false);
				methods.Add("plug");
			}
			catch (LabException exception)
			{
				failures.Add($"plug: {exception.Message}");
			}
		}

		if (Has(device, "ha-webhook"))
		{
			try
			{
				Webhook(host, device, "on", true);
				methods.Add("ha-webhook");
			}
			catch (LabException exception)
			{
				failures.Add($"ha-webhook: {exception.Message}");
			}
		}

		if (methods.Count == 0 && failures.Count == 0)
			throw new LabException("unsupported", $"Device {device.Name} has no power method configured (power= in device.txt).");

		if (methods.Count == 0)
			throw new LabException("internal", $"Power-on failed for device {device.Name}: {string.Join("; ", failures)}");

		foreach (var failure in failures)
			host.Log.Write("power", $"device {device.Name}: power-on via {failure} (the other method carried it).");

		device.LastPowerAction = "on";
		host.SendDeviceEvent(device, $"power=on method={string.Join("+", methods)}");
	}

	public static void Off(LabHost host, Device device) => Switch(host, device, "off");

	public static void Cycle(LabHost host, Device device) => Switch(host, device, "cycle");

	internal static bool IsShared(LabHost host, Device device)
	{
		if (Has(device, "ha-webhook") && host.PowerSwitches.TryResolve(device.Mac, out var switchName, out _))
			return host.PowerSwitches.IsShared(switchName);

		return device.Config?.PowerShared == true;
	}

	private static void CheckSharedSwitch(LabHost host, Device device)
	{
		var registryBacked = Has(device, "ha-webhook") && host.PowerSwitches.TryResolve(device.Mac, out _, out _);
		string switchName = null;

		if (registryBacked)
			host.PowerSwitches.TryResolve(device.Mac, out switchName, out _);
		else if (device.Config?.PowerShared != true)
			return;
		else if (string.IsNullOrWhiteSpace(device.Config.PowerDevice))
			throw new LabException("bad-config", $"Device {device.Name} declares a shared switch without power-device=.");

		foreach (var other in host.Devices.Devices)
		{
			if (other == device)
				continue;

			var sameSwitch = registryBacked
				? host.PowerSwitches.Feeds(other.Mac, switchName)
				: !(Has(other, "ha-webhook") && host.PowerSwitches.Contains(other.Mac))
					&& StringComparer.OrdinalIgnoreCase.Equals(device.Config.PowerDevice, other.Config?.PowerDevice);

			if (sameSwitch && other.IsLeased)
				throw new LabException("power-busy", $"Power switch for device {device.Name} also feeds busy device {other.Name}.");
		}
	}

	private static void Switch(LabHost host, Device device, string action)
	{
		lock (host.Devices.SyncRoot)
		{
			var ha = Has(device, "ha-webhook");

			if (!ha && !Has(device, "plug"))
				throw new LabException("unsupported", $"Device {device.Name} cannot be powered {action}: its power methods cannot switch it.");

			CheckSharedSwitch(host, device);

			if (action == "cycle")
			{
				Webhook(host, device, "off", ha);
				device.LastPowerAction = "off";
				Thread.Sleep(TimeSpan.FromSeconds(3));
				Webhook(host, device, "on", ha);
			}
			else
				Webhook(host, device, action, ha);

			device.LastPowerAction = action == "off" ? "off" : "on";
			host.SendDeviceEvent(device, $"power={action} method={(ha ? "ha-webhook" : "plug")}");
		}
	}

	private static void Webhook(LabHost host, Device device, string action, bool useRegistry)
	{
		var config = device.Config;
		var url = action == "on" ? config?.PowerWebhookOn : config?.PowerWebhookOff;
		var name = config?.PowerDevice ?? device.Name;

		if (useRegistry && host.PowerSwitches.TryResolve(device.Mac, out _, out var powerSwitch))
		{
			url = action == "on" ? powerSwitch.UrlOn : powerSwitch.UrlOff;
			name = powerSwitch.Name;
		}

		var payload = System.Text.Json.JsonSerializer.Serialize(new { device = name });
		Post(device, url, payload);
	}

	private static void Post(Device device, string url, string payload)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
			throw new LabException("bad-config", $"Device {device.Name} has a missing or invalid power webhook URL.");

		using var body = new StringContent(payload, Encoding.UTF8, "application/json");

		try
		{
			using var response = Http.PostAsync(uri, body).GetAwaiter().GetResult();

			if (!response.IsSuccessStatusCode)
				throw new LabException("internal", $"The power webhook for device {device.Name} answered {(int)response.StatusCode}.");
		}
		catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
		{
			throw new LabException("internal", $"The power webhook for device {device.Name} is unreachable or timed out; endpoint details suppressed.");
		}
	}
}
