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

	private static readonly string[] SwitchKinds = ["ha-webhook", "generic-webhook", "shelly-gen1", "shelly-gen2", "tasmota"];

	private static string SwitchKind(Device device) => SwitchKinds.FirstOrDefault(kind => Has(device, kind));

	internal static bool HasSwitch(Device device) => Has(device, "plug") || SwitchKind(device) != null;

	internal static void ValidateConfig(LabHost host, DeviceConfig config)
	{
		if (config == null || !host.TryResolvePowerSwitch(config, out _, out var powerSwitch))
			return;

		ValidateSwitchConfig(config, powerSwitch.Kind);
	}

	internal static void ValidateSwitchConfig(DeviceConfig config, string switchKind)
	{
		var methods = (config.Power ?? "").Split('+', StringSplitOptions.TrimEntries);
		var kinds = methods.Where(SwitchKinds.Contains).ToArray();

		if (kinds.Length != 1 || kinds[0] != switchKind || methods.Contains("plug") || config.PowerSharedDeclared || config.PowerShared)
			throw new LabException("bad-config", $"Device {config.Name} power method or sharing declaration does not match its defined switch.");
	}

	internal static bool HasPowerMethod(Device device)
		=> device.Config?.Kind == "virtual-qemu" || PowerMethodName(device).Length > 0;

	private static string PowerMethodName(Device device)
	{
		if (device.Config?.Kind == "virtual-qemu")
			return "qemu";

		var methods = new List<string>();

		if (Has(device, "wol"))
			methods.Add("wol");
		if (Has(device, "plug"))
			methods.Add("plug");
		if (SwitchKind(device) is { } kind)
			methods.Add(kind);

		return string.Join("+", methods);
	}

	public static void On(LabHost host, Device device)
	{
		lock (host.Devices.SyncRoot)
		{
			ValidateConfig(host, device.Config);

			if (HasSwitch(device))
				CheckSharedSwitch(host, device);

			var method = PowerMethodName(device);

			if (method.Length == 0)
				throw new LabException("unsupported", $"Device {device.Name} has no power method configured (power= in device.txt).");

			host.BeginPowerTransition(device, "starting", method);
			string methods;

			try
			{
				methods = OnCore(host, device);
			}
			catch (LabException exception)
			{
				host.CompletePowerTransition(device, "off", method, exception.Code);
				throw;
			}
			catch (Exception exception)
			{
				host.CompletePowerTransition(device, "off", method, "internal");
				throw new LabException("internal", $"Power-on failed for device {device.Name}: {exception.Message}");
			}

			host.CompletePowerTransition(device, "on", methods);
			host.ArmProfilePowerOff(device);
		}
	}

	private static string OnCore(LabHost host, Device device)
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

		var kind = SwitchKind(device);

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

		return string.Join("+", methods);
	}

	public static void Off(LabHost host, Device device) => Switch(host, device, "off");

	public static void Cycle(LabHost host, Device device) => Switch(host, device, "cycle");

	internal static bool IsShared(LabHost host, Device device)
	{
		if (device.Config != null && host.TryResolvePowerSwitch(device.Config, out var switchName, out _))
			return host.Devices.Devices.Count(other => StringComparer.OrdinalIgnoreCase.Equals(other.Config?.PowerDevice, switchName)) > 1;

		return device.Config?.PowerShared == true;
	}

	private static void CheckSharedSwitch(LabHost host, Device device)
	{
		ValidateConfig(host, device.Config);
		var defined = device.Config != null && host.TryResolvePowerSwitch(device.Config, out _, out _);
		var switchName = device.Config?.PowerDevice;

		if (!defined && device.Config?.PowerShared != true)
			return;

		if (string.IsNullOrWhiteSpace(switchName))
			throw new LabException("bad-config", $"Device {device.Name} declares a shared switch without power-device=.");

		foreach (var other in host.Devices.Devices)
		{
			if (other == device || other.Config == null)
				continue;

			var otherName = other.Config.PowerDevice;
			var sameSwitch = StringComparer.OrdinalIgnoreCase.Equals(switchName, otherName);

			if (sameSwitch && other.ActiveRun != null)
				throw new LabException("power-busy", $"Power switch for device {device.Name} also feeds busy device {other.Name}.");
		}
	}

	private static void Switch(LabHost host, Device device, string action)
	{
		lock (host.Devices.SyncRoot)
		{
			var kind = SwitchKind(device);
			ValidateConfig(host, device.Config);

			if (kind == null && !Has(device, "plug"))
				throw new LabException("unsupported", $"Device {device.Name} cannot be powered {action}: its power methods cannot switch it.");

			CheckSharedSwitch(host, device);
			var method = kind ?? "plug";

			void Set(bool on)
			{
				if (kind == null)
					Webhook(device, on);
				else
					SetSwitch(host, device, kind, on);
			}

			if (action == "cycle")
			{
				Transition(host, device, "stopping", "off", method, () => Set(false));
				host.ClearPowerOff(device);
				Thread.Sleep(TimeSpan.FromSeconds(3));
				Transition(host, device, "starting", "on", method, () => Set(true));
				host.ArmProfilePowerOff(device);
				return;
			}

			var isOn = action == "on";
			Transition(host, device, isOn ? "starting" : "stopping", isOn ? "on" : "off", method, () => Set(isOn));

			if (isOn)
				host.ArmProfilePowerOff(device);
			else
				host.ClearPowerOff(device);
		}
	}

	private static void Transition(LabHost host, Device device, string stage, string completedStage, string method, Action operation)
	{
		host.BeginPowerTransition(device, stage, method);

		try
		{
			operation();
			host.CompletePowerTransition(device, completedStage, method);
		}
		catch (LabException exception)
		{
			host.CompletePowerTransition(device, "off", method, exception.Code);
			throw;
		}
		catch (Exception exception)
		{
			host.CompletePowerTransition(device, "off", method, "internal");
			throw new LabException("internal", $"Power action failed for device {device.Name}: {exception.Message}");
		}
	}

	private static void SetSwitch(LabHost host, Device device, string kind, bool on)
	{
		var powerSwitch = ResolveSwitch(host, device, kind);
		SwitchPowerHardware.Set(powerSwitch, on);

		if (kind is "shelly-gen1" or "shelly-gen2" or "tasmota")
		{
			var measured = SwitchPowerHardware.GetStatus(powerSwitch);

			if (measured.On != on)
				throw new LabException("internal", $"Power switch did not confirm {(on ? "on" : "off")} for device {device.Name}.");
		}

		if (host.TryResolvePowerSwitch(device.Config, out var switchName, out _))
			host.RecordSwitchPower(switchName, on);
	}

	private static PowerSwitch ResolveSwitch(LabHost host, Device device, string kind)
	{
		ValidateConfig(host, device.Config);

		if (host.TryResolvePowerSwitch(device.Config, out _, out var powerSwitch))
			return powerSwitch;

		var config = device.Config;
		powerSwitch = new PowerSwitch(kind, config.PowerWebhookOn, config.PowerWebhookOff, config.PowerDevice ?? device.Name,
			config.PowerAddress, config.PowerTokenOn, config.PowerTokenOff, config.PowerRelay);

		if (!PowerSwitchStore.IsValid(powerSwitch))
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
