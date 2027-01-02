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

	internal static void ValidateRegistry(LabHost host, Device device) => ValidateConfig(host, device.Config);

	internal static void ValidateConfig(LabHost host, DeviceConfig config)
	{
		if (config == null || !host.TryResolvePowerSwitch(config, out _, out var powerSwitch))
			return;

		ValidateSwitchConfig(config, powerSwitch.Kind);
	}

	internal static void ValidateSwitchConfig(DeviceConfig config, string switchKind)
	{
		var methods = (config.Power ?? "").Split('+', StringSplitOptions.TrimEntries);
		var kinds = methods.Where(RegistryKinds.Contains).ToArray();

		if (kinds.Length != 1 || kinds[0] != switchKind || methods.Contains("plug") || config.PowerSharedDeclared || config.PowerShared)
			throw new LabException("bad-config", $"Device {config.Name} power method or sharing declaration does not match its defined switch.");
	}

	internal static SwitchPowerStatus Status(LabHost host, Device device)
	{
		ValidateRegistry(host, device);
		var kind = RegistryKind(device);

		if (kind is not ("shelly-gen1" or "shelly-gen2" or "tasmota"))
			return null;

		return SwitchPowerHardware.GetStatus(ResolveSwitch(host, device, kind));
	}

	public static void On(LabHost host, Device device)
	{
		lock (host.Devices.SyncRoot)
		{
			ValidateRegistry(host, device);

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
		if (device.Config != null && host.TryResolvePowerSwitch(device.Config, out var switchName, out _))
			return host.Devices.Devices.Count(other => StringComparer.OrdinalIgnoreCase.Equals(host.PowerSwitchAssociation(other.Config), switchName)) > 1;

		return device.Config?.PowerShared == true;
	}

	private static void CheckSharedSwitch(LabHost host, Device device)
	{
		ValidateRegistry(host, device);
		var defined = device.Config != null && host.TryResolvePowerSwitch(device.Config, out _, out _);
		var switchName = defined ? host.PowerSwitchAssociation(device.Config) : device.Config?.PowerDevice;

		if (!defined && device.Config?.PowerShared != true)
			return;

		if (string.IsNullOrWhiteSpace(switchName))
			throw new LabException("bad-config", $"Device {device.Name} declares a shared switch without power-device=.");

		foreach (var other in host.Devices.Devices)
		{
			if (other == device || other.Config == null)
				continue;

			var otherName = defined ? host.PowerSwitchAssociation(other.Config) : other.Config.PowerDevice;
			var sameSwitch = StringComparer.OrdinalIgnoreCase.Equals(switchName, otherName);

			if (sameSwitch && other.ActiveRun != null)
				throw new LabException("power-busy", $"Power switch for device {device.Name} also feeds busy device {other.Name}.");
		}
	}

	private static void Switch(LabHost host, Device device, string action)
	{
		lock (host.Devices.SyncRoot)
		{
			var kind = RegistryKind(device);
			ValidateRegistry(host, device);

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
	{
		var powerSwitch = ResolveSwitch(host, device, kind);
		SwitchPowerHardware.Set(powerSwitch, on);

		if (host.TryResolvePowerSwitch(device.Config, out var switchName, out _))
			host.RecordSwitchPower(switchName, on);
	}

	private static PowerSwitch ResolveSwitch(LabHost host, Device device, string kind)
	{
		ValidateRegistry(host, device);

		if (host.TryResolvePowerSwitch(device.Config, out _, out var powerSwitch))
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
