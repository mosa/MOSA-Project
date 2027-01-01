// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Mosa.Utility.Lab;

internal sealed record SwitchPowerStatus(bool On, double? Watts);

internal static class SwitchPowerHardware
{
	private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };

	internal static bool IsAddress(string address, bool allowPort)
	{
		if (string.IsNullOrWhiteSpace(address) || address.Contains('/') || address.Contains('?') || address.Contains('#') || address.Contains('@'))
			return false;

		if (!allowPort)
			return Uri.CheckHostName(address) != UriHostNameType.Unknown;

		return Uri.TryCreate("http://" + address + "/", UriKind.Absolute, out var uri) && uri.Host.Length > 0;
	}

	internal static string HaUrl(PowerSwitch powerSwitch, bool on)
	{
		var uri = new UriBuilder("http", powerSwitch.Address, 8123)
		{
			Path = "/api/webhook/" + Uri.EscapeDataString(on ? powerSwitch.TokenOn : powerSwitch.TokenOff),
		};

		return uri.Uri.AbsoluteUri;
	}

	internal static void Set(PowerSwitch powerSwitch, bool on)
	{
		var state = on ? "on" : "off";
		var relay = powerSwitch.Relay ?? (powerSwitch.Kind == "tasmota" ? 1 : 0);
		var address = powerSwitch.Address;

		switch (powerSwitch.Kind)
		{
			case "ha-webhook":
			case "generic-webhook":
				var url = powerSwitch.Kind == "ha-webhook" ? HaUrl(powerSwitch, on) : on ? powerSwitch.UrlOn : powerSwitch.UrlOff;
				Send(HttpMethod.Post, url, JsonSerializer.Serialize(new { device = powerSwitch.Name }));
				break;

			case "shelly-gen1":
				Send(HttpMethod.Get, $"http://{address}/relay/{relay}?turn={state}");
				break;

			case "shelly-gen2":
				Send(HttpMethod.Post, $"http://{address}/rpc", JsonSerializer.Serialize(new { id = 1, method = "Switch.Set", @params = new { id = relay, on } }), rpc: true);
				break;

			case "tasmota":
				Send(HttpMethod.Get, $"http://{address}/cm?cmnd={Uri.EscapeDataString($"Power{relay} {state.ToUpperInvariant()}")}");
				break;

			default:
				throw new LabException("bad-config", "Unsupported power switch kind.");
		}
	}

	internal static SwitchPowerStatus GetStatus(PowerSwitch powerSwitch)
	{
		var relay = powerSwitch.Relay ?? (powerSwitch.Kind == "tasmota" ? 1 : 0);
		var address = powerSwitch.Address;

		try
		{
			switch (powerSwitch.Kind)
			{
				case "shelly-gen2":
					using (var json = JsonDocument.Parse(Send(HttpMethod.Post, $"http://{address}/rpc", JsonSerializer.Serialize(new { id = 1, method = "Switch.GetStatus", @params = new { id = relay } }), rpc: true)))
					{
						var result = json.RootElement.GetProperty("result");

						return new SwitchPowerStatus(result.GetProperty("output").GetBoolean(), OptionalNumber(result, "apower"));
					}
				case "shelly-gen1":
					using (var json = JsonDocument.Parse(Send(HttpMethod.Get, $"http://{address}/status")))
					{
						var root = json.RootElement;
						var on = root.GetProperty("relays")[relay].GetProperty("ison").GetBoolean();
						double? watts = null;

						if (root.TryGetProperty("meters", out var meters) && meters.ValueKind == JsonValueKind.Array && meters.GetArrayLength() > relay)
							watts = OptionalNumber(meters[relay], "power");

						return new SwitchPowerStatus(on, watts);
					}
				case "tasmota":
					using (var state = JsonDocument.Parse(Send(HttpMethod.Get, $"http://{address}/cm?cmnd=Status%2011")))
					using (var energy = JsonDocument.Parse(Send(HttpMethod.Get, $"http://{address}/cm?cmnd=Status%208")))
					{
						var status = state.RootElement.GetProperty("StatusSTS");
						var field = "POWER" + relay.ToString(CultureInfo.InvariantCulture);

						if (relay == 1 && !status.TryGetProperty(field, out _))
							field = "POWER";

						var value = status.GetProperty(field).GetString();

						if (value is not ("ON" or "OFF"))
							throw new JsonException("Invalid relay state.");

						double? watts = null;
						var sensor = energy.RootElement.GetProperty("StatusSNS");

						if (sensor.TryGetProperty("ENERGY", out var meter))
							watts = OptionalNumber(meter, "Power");

						return new SwitchPowerStatus(value == "ON", watts);
					}
				default:
					throw new LabException("unsupported", "This power switch does not report status.");
			}
		}
		catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
		{
			throw new LabException("internal", "Power switch returned an invalid status response.");
		}
	}

	private static double? OptionalNumber(JsonElement element, string name)
	{
		if (!element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
			return null;

		return value.GetDouble();
	}

	private static string Send(HttpMethod method, string url, string payload = null, bool rpc = false)
	{
		if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
			throw new LabException("bad-config", "Power switch has a missing or invalid endpoint.");

		using var request = new HttpRequestMessage(method, uri);

		if (payload != null)
			request.Content = new StringContent(payload, Encoding.UTF8, "application/json");

		try
		{
			using var response = Http.Send(request);

			if (!response.IsSuccessStatusCode)
				throw new LabException("internal", $"Power switch answered HTTP {(int)response.StatusCode}.");

			var body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();

			if (rpc)
			{
				using var json = JsonDocument.Parse(body);

				if (json.RootElement.TryGetProperty("error", out _))
					throw new LabException("internal", "Power switch RPC returned an error.");

				if (!json.RootElement.TryGetProperty("result", out _))
					throw new LabException("internal", "Power switch RPC returned no result.");
			}

			return body;
		}
		catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException)
		{
			throw new LabException("internal", "Power switch is unreachable, timed out, or returned invalid JSON; endpoint details suppressed.");
		}
	}
}
