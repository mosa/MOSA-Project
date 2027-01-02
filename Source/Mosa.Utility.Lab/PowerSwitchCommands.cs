// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

public sealed partial class CommandDispatcher
{
	private static string SwitchName(Dictionary<string, string> pairs, List<string> bare)
	{
		if (bare.Count != 0 || !pairs.Remove("name", out var name) || string.IsNullOrWhiteSpace(name))
			throw new LabException("bad-command", "A power switch requires name=<name>.");

		return name;
	}

	private void RegisterPowerSwitch(Session session, Dictionary<string, string> pairs, List<string> bare)
	{
		if (bare.Any(word => word != "-override") || bare.Count > 1)
			throw new LabException("bad-command", "register power-switch accepts only -override.");

		bare.Clear();
		var name = SwitchName(pairs, bare);
		var ifMissing = false;

		if (pairs.Remove("if-missing", out var text) && !bool.TryParse(text, out ifMissing))
			throw new LabException("bad-value", "if-missing must be true or false.");

		if (!pairs.TryGetValue("kind", out var kind) || string.IsNullOrEmpty(kind))
			throw new LabException("bad-value", "kind is required.");

		lock (host.Devices.SyncRoot)
		{
			var exists = host.HomePowerSwitches.Names.Contains(name, StringComparer.OrdinalIgnoreCase);

			if (!(exists && ifMissing))
			{
				if (!exists)
					ValidateMappedDevices(name, kind);

				host.HomePowerSwitches.Register(name, pairs);
			}
		}

		session.SendLine($"OK power-switch={name} registered");
	}

	private void ConfigPowerSwitch(Session session, Dictionary<string, string> pairs, List<string> bare)
	{
		var name = SwitchName(pairs, bare);

		if (pairs.Count == 0)
			throw new LabException("bad-command", "config power-switch requires fields to update.");

		lock (host.Devices.SyncRoot)
		{
			if (!host.HomePowerSwitches.TryGet(name, out _))
				throw new LabException("unknown-switch", $"Power switch {name} is not defined.");

			var fields = new Dictionary<string, string>(host.HomePowerSwitches.GetDefinitionFields(name), StringComparer.Ordinal);

			foreach (var pair in pairs)
				fields[pair.Key] = pair.Value;

			var updated = PowerSwitchStore.ParseDefinition(name, fields);
			ValidateMappedDevices(name, updated.Kind);
			host.HomePowerSwitches.Update(name, pairs);
		}

		session.SendLine($"OK power-switch={name} updated");
	}

	private void ShowPowerSwitch(Session session, Dictionary<string, string> pairs, List<string> bare)
	{
		var name = SwitchName(pairs, bare);

		if (pairs.Count != 0)
			throw new LabException("bad-command", "show power-switch accepts only name=.");

		lock (host.Devices.SyncRoot)
		{
			if (!host.HomePowerSwitches.TryGet(name, out var powerSwitch))
				throw new LabException("unknown-switch", $"Power switch {name} is not defined.");

			var fields = host.HomePowerSwitches.GetDefinitionFields(name);

			foreach (var pair in fields)
			{
				var value = pair.Key is "token-on" or "token-off" ? (string.IsNullOrEmpty(pair.Value) ? "unset" : "set") : Channel.Quote(pair.Value);
				session.SendLine($"# power-switch={name} {pair.Key}={value}");
			}

			if (powerSwitch.Kind == "ha-webhook")
			{
				if (!fields.ContainsKey("token-on")) session.SendLine($"# power-switch={name} token-on=unset");
				if (!fields.ContainsKey("token-off")) session.SendLine($"# power-switch={name} token-off=unset");
			}
		}

		session.SendLine($"OK power-switch={name}");
	}

	private void ListPowerSwitches(Session session, Dictionary<string, string> pairs, List<string> bare)
	{
		if (pairs.Count != 0 || bare.Count != 0)
			throw new LabException("bad-command", "list power-switches takes no arguments.");

		lock (host.Devices.SyncRoot)
		{
			var names = host.PowerSwitchNames();

			foreach (var name in names)
			{
				try
				{
					if (!host.HomePowerSwitches.TryGet(name, out var powerSwitch))
						continue;

					var count = host.Devices.Devices.Count(device => StringComparer.OrdinalIgnoreCase.Equals(device.Config?.PowerDevice, name));
					session.SendLine($"# switch={name} kind={powerSwitch.Kind} devices={count}");
				}
				catch (LabException exception) when (exception.Code == "bad-config")
				{
					session.SendLine($"# switch={name} error=bad-config");
				}
			}

			session.SendLine($"OK switches={names.Count}");
		}
	}

	private void UnregisterPowerSwitch(Session session, Dictionary<string, string> pairs, List<string> bare)
	{
		var all = bare.Count == 1 && bare[0] == "all" && pairs.Count == 0;
		var selected = all ? null : SwitchName(pairs, bare);

		if (!all && pairs.Count != 0)
			throw new LabException("bad-command", "unregister power-switch accepts only name= or all.");

		lock (host.Devices.SyncRoot)
		{
			var defined = host.PowerSwitchNames();
			var names = all ? defined : defined.Where(name => StringComparer.OrdinalIgnoreCase.Equals(name, selected)).ToArray();

			if (!all && names.Count == 0)
				throw new LabException("unknown-switch", $"Power switch {selected} is not defined.");

			foreach (var name in names)
			{
				foreach (var device in host.Devices.Devices.Where(device => StringComparer.OrdinalIgnoreCase.Equals(device.Config?.PowerDevice, name)))
				{
					device.ApplyConfig(device.Config with { PowerDevice = null });
					session.SendLine($"# device={device.Name} power-device=none");
				}

				host.HomePowerSwitches.Remove(name);
				host.ForgetSwitchPower(name);

				if (all)
					session.SendLine($"# switch={name} removed");
			}

			if (all)
				session.SendLine($"OK switches={names.Count}");
			else
				session.SendLine($"OK power-switch={selected} removed");
		}
	}

	private void ValidateMappedDevices(string name, string kind)
	{
		foreach (var device in host.Devices.Devices)
		{
			if (StringComparer.OrdinalIgnoreCase.Equals(device.Config?.PowerDevice, name))
				PowerDriver.ValidateSwitchConfig(device.Config, kind);
		}
	}
}
