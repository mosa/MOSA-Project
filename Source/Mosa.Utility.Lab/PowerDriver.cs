// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

// Physical power methods and shared-switch coordination (spec 6.3).
internal static class PowerDriver
{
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

	private static readonly string[] RegistryKinds = ["ha-webhook", "generic-webhook", "shelly-gen1", "shelly-gen2", "tasmota"];

	private static string RegistryKind(Device device) => RegistryKinds.FirstOrDefault(kind => Has(device, kind));

	internal static bool HasSwitch(Device device) => Has(device, "plug") || RegistryKind(device) != null;

	internal static void ValidateRegistry(LabHost host, Device device)
	{
		if (device.Config == null || !host.PowerSwitches.TryResolve(device.Mac, out _, out var powerSwitch))
			return;

		var kind = RegistryKind(device);

		if (!string.Equals(kind, powerSwitch.Kind, StringComparison.Ordinal) || RegistryKinds.Count(item => Has(device, item)) != 1)
			throw new LabException("bad-config", $"Device {device.Name} power method does not match its registry switch kind.");
	}

	internal static SwitchPowerStatus Status(LabHost host, Device device)
	{
		var kind = RegistryKind(device);

		if (kind is not ("shelly-gen1" or "shelly-gen2" or "tasmota"))
			return null;

		return SwitchPowerHardware.GetStatus(ResolveSwitch(host, device, kind));
	}

	public static void On(LabHost host, Device device)
	{
		lock (host.Devices.SyncRoot)
		{
			if (HasSwitch(device))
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
				Webhook(device, true);
				methods.Add("plug");
			}
			catch (LabException exception)
			{
				failures.Add($"plug: {exception.Message}");
			}
		}

		var kind = RegistryKind(device);

		if (kind != null)
		{
			try
			{
				SetSwitch(host, device, kind, true);
				methods.Add(kind);
			}
			catch (LabException exception)
			{
				failures.Add($"{kind}: {exception.Message}");
			}
		}

		if (methods.Count == 0 && failures.Count == 0)
			throw new LabException("unsupported", $"Device {device.Name} has no power method configured (power= in device.txt).");

		if (methods.Count == 0)
			throw new LabException("internal", $"Power-on failed for device {device.Name}: {string.Join("; ", failures)}");

		foreach (var failure in failures)
			host.Log.Write("power", $"device {device.Name}: power-on via {failure} (the other method carried it).");

		device.LastPowerAction = "on";
		host.ArmProfilePowerOff(device);
		host.SendDeviceEvent(device, $"power=on method={string.Join("+", methods)}");
	}

	public static void Off(LabHost host, Device device) => Switch(host, device, "off");

	public static void Cycle(LabHost host, Device device) => Switch(host, device, "cycle");

	internal static bool IsShared(LabHost host, Device device)
	{
		if (RegistryKind(device) != null && host.PowerSwitches.TryResolve(device.Mac, out var switchName, out _))
			return host.PowerSwitches.IsShared(switchName);

		return device.Config?.PowerShared == true;
	}

	private static void CheckSharedSwitch(LabHost host, Device device)
	{
		ValidateRegistry(host, device);
		var registryBacked = RegistryKind(device) != null && host.PowerSwitches.TryResolve(device.Mac, out _, out _);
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
				: !(RegistryKind(other) != null && host.PowerSwitches.Contains(other.Mac))
					&& StringComparer.OrdinalIgnoreCase.Equals(device.Config.PowerDevice, other.Config?.PowerDevice);

			if (sameSwitch && other.IsLeased)
				throw new LabException("power-busy", $"Power switch for device {device.Name} also feeds busy device {other.Name}.");
		}
	}

	private static void Switch(LabHost host, Device device, string action)
	{
		lock (host.Devices.SyncRoot)
		{
			var kind = RegistryKind(device);

			if (kind == null && !Has(device, "plug"))
				throw new LabException("unsupported", $"Device {device.Name} cannot be powered {action}: its power methods cannot switch it.");

			CheckSharedSwitch(host, device);

			void Set(bool on)
			{
				if (kind == null)
					Webhook(device, on);
				else
					SetSwitch(host, device, kind, on);
			}

			if (action == "cycle")
			{
				Set(false);
				device.LastPowerAction = "off";
				Thread.Sleep(TimeSpan.FromSeconds(3));
				Set(true);
			}
			else
				Set(action == "on");

			device.LastPowerAction = action == "off" ? "off" : "on";

			if (action == "off")
				host.ClearPowerOff(device);
			else
				host.ArmProfilePowerOff(device);

			host.SendDeviceEvent(device, $"power={action} method={kind ?? "plug"}");
		}
	}

	private static void SetSwitch(LabHost host, Device device, string kind, bool on)
		=> SwitchPowerHardware.Set(ResolveSwitch(host, device, kind), on);

	private static PowerSwitch ResolveSwitch(LabHost host, Device device, string kind)
	{
		ValidateRegistry(host, device);

		if (host.PowerSwitches.TryResolve(device.Mac, out _, out var powerSwitch))
			return powerSwitch;

		var config = device.Config;
		powerSwitch = new PowerSwitch(kind, config.PowerWebhookOn, config.PowerWebhookOff, config.PowerDevice ?? device.Name,
			config.PowerAddress, config.PowerTokenOn, config.PowerTokenOff, config.PowerRelay);

		if (!PowerSwitchRegistry.Valid(powerSwitch))
			throw new LabException("bad-config", $"Device {device.Name} has invalid {kind} power configuration.");

		return powerSwitch;
	}

	private static void Webhook(Device device, bool on)
	{
		var config = device.Config;
		var powerSwitch = new PowerSwitch("generic-webhook", config?.PowerWebhookOn, config?.PowerWebhookOff, config?.PowerDevice ?? device.Name);
		SwitchPowerHardware.Set(powerSwitch, on);
	}
}
