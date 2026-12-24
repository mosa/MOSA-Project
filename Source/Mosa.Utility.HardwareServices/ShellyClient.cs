// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net.Http.Json;
using System.Text.Json;

namespace Mosa.Utility.HardwareServices;

public static class ShellyClient
{
	public static async Task<bool> GetStatusAsync(string address, CancellationToken token)
	{
		using var client = CreateClient(address);
		return await ReadStatusAsync(client, token);
	}

	public static async Task<bool> SetAsync(string address, bool on, CancellationToken token)
	{
		using var client = CreateClient(address);
		using var set = await CallAsync(client, "Switch.Set", new { id = 0, on }, token);
		if (!set.RootElement.GetProperty("result").TryGetProperty("was_on", out var previous) || previous.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
			throw new IOException("Shelly returned an invalid Switch.Set response; the switch state is unknown.");
		var isOn = await ReadStatusAsync(client, token);
		if (isOn != on)
			throw new IOException("Shelly switch did not reach the requested state.");
		return isOn;
	}

	private static HttpClient CreateClient(string address)
	{
		if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttp ||
			!string.IsNullOrEmpty(uri.UserInfo) || uri.AbsolutePath != "/" || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
			throw new ArgumentException("Shelly address must be an HTTP origin without credentials or a path.");
		var handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false };
		return new HttpClient(handler) { BaseAddress = uri, Timeout = TimeSpan.FromSeconds(10) };
	}

	private static async Task<bool> ReadStatusAsync(HttpClient client, CancellationToken token)
	{
		using var status = await CallAsync(client, "Switch.GetStatus", new { id = 0 }, token);
		if (!status.RootElement.GetProperty("result").TryGetProperty("output", out var output) || output.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
			throw new IOException("Shelly returned an invalid switch status.");
		return output.GetBoolean();
	}

	private static async Task<JsonDocument> CallAsync(HttpClient client, string method, object parameters, CancellationToken token)
	{
		using var content = JsonContent.Create(new { id = 1, method, @params = parameters });
		await content.LoadIntoBufferAsync(token);
		using var response = await client.PostAsync("/rpc", content, token);
		if (!response.IsSuccessStatusCode)
			throw new HttpRequestException($"Shelly {method} returned HTTP {(int)response.StatusCode}. Authentication is not supported by this tool.");
		var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(token), cancellationToken: token);
		var root = document.RootElement;
		if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.Number || !id.TryGetInt32(out var requestId) || requestId != 1 ||
			root.TryGetProperty("error", out _) || !root.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.Object)
		{
			document.Dispose();
			throw new IOException($"Shelly {method} returned an invalid response or an RPC error.");
		}
		return document;
	}
}
