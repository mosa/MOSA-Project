// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;

namespace Mosa.Utility.Lab;

// Physical power (spec 6.3). The methods a device declares in
// power= decide what the lab can do:
//
//   wol   - a Wake-on-LAN magic packet. On only: a packet
//           cannot turn a machine off.
//   plug  - a smart plug the lab switches through a webhook:
//           a POST of {"action": "on|off|cycle", "device":
//           <power-device>} to the device's power-webhook= URL
//           (on Phil's bench, the Home Assistant automation
//           Phil built for exactly this). Fire-and-forget: the
//           lab records the action it took, and power status
//           for a physical device is that record, never a
//           pretense of measured state.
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
				Plug(device, "on");
				methods.Add("plug");
			}
			catch (LabException exception)
			{
				failures.Add($"plug: {exception.Message}");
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

	public static void Off(LabHost host, Device device)
	{
		if (!Has(device, "plug"))
			throw new LabException("unsupported", $"Device {device.Name} cannot be powered off: its power methods ({device.Config?.Power ?? "none"}) cannot switch it off.");

		Plug(device, "off");
		device.LastPowerAction = "off";
		host.SendDeviceEvent(device, "power=off method=plug");
	}

	public static void Cycle(LabHost host, Device device)
	{
		if (!Has(device, "plug"))
			throw new LabException("unsupported", $"Device {device.Name} cannot be power-cycled: its power methods ({device.Config?.Power ?? "none"}) cannot switch it off and on.");

		Plug(device, "cycle");
		device.LastPowerAction = "on";
		host.SendDeviceEvent(device, "power=cycle method=plug");
	}

	private static void Plug(Device device, string action)
	{
		var config = device.Config;
		var url = config?.PowerWebhook ?? throw new LabException("bad-config", $"Device {device.Name} uses power=plug but has no power-webhook= in device.txt.");
		var payload = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string>
		{
			["action"] = action,
			["device"] = config.PowerDevice ?? device.Name,
		});
		var body = new StringContent(payload, Encoding.UTF8, "application/json");

		try
		{
			using var response = Http.PostAsync(url, body).GetAwaiter().GetResult();

			if (!response.IsSuccessStatusCode)
				throw new LabException("internal", $"The power webhook for device {device.Name} answered {(int)response.StatusCode}.");
		}
		catch (HttpRequestException exception)
		{
			throw new LabException("internal", $"The power webhook for device {device.Name} is unreachable: {exception.Message}");
		}
	}
}
