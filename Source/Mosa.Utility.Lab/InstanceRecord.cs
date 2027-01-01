// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

// The live-instance record, <home>/instance.txt (spec 16.3): the
// lab's instance ID, port, PID and start time, plus the table of
// children it has started. It doubles as the home lock.
public sealed class InstanceRecord
{
	public string InstanceId { get; set; }

	public int Port { get; set; }

	public int LabPid { get; set; }

	public DateTimeOffset LabStarted { get; set; }

	public List<ChildEntry> Children { get; } = new List<ChildEntry>();

	public sealed record ChildEntry(string Device, int Pid, DateTimeOffset Started, string QmpSocket, string PidFile);

	// Instance IDs are two groups of three, digit or letter
	// (K7Q-3XD): identification on a trusted LAN, not a secret.
	public static string NewInstanceId()
	{
		const string alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";

		var chars = new char[7];
		chars[3] = '-';

		for (var i = 0; i < chars.Length; i++)
		{
			if (i == 3)
				continue;

			chars[i] = alphabet[Random.Shared.Next(alphabet.Length)];
		}

		return new string(chars);
	}

	// Live means the recorded PID is a running process whose start
	// time matches the record (PIDs are reused; the pair is the
	// identity). A record that is not live is stale, never a lock.
	public bool IsLive()
	{
		try
		{
			using var process = System.Diagnostics.Process.GetProcessById(LabPid);

			return Math.Abs((process.StartTime - LabStarted).TotalSeconds) < 2;
		}
		catch (ArgumentException)
		{
			return false;
		}
	}

	public string ToText()
	{
		var values = new List<KeyValuePair<string, string>>
		{
			new("instance", InstanceId),
			new("port", Port.ToString()),
			new("pid", LabPid.ToString()),
			new("started", LabStarted.ToString("o")),
		};

		for (var i = 0; i < Children.Count; i++)
		{
			var child = Children[i];
			values.Add(new($"child.{i}.device", child.Device));
			values.Add(new($"child.{i}.pid", child.Pid.ToString()));
			values.Add(new($"child.{i}.started", child.Started.ToString("o")));
			values.Add(new($"child.{i}.qmp", child.QmpSocket ?? ""));
			values.Add(new($"child.{i}.pidfile", child.PidFile ?? ""));
		}

		return KeyValues.Format(values);
	}

	public static bool TryParse(string text, out InstanceRecord record, out string error)
	{
		record = null;

		if (!KeyValues.TryParse(text, out var values, out error))
			return false;

		if (!values.TryGetValue("instance", out var instance) ||
			!values.TryGetValue("pid", out var pidText) || !int.TryParse(pidText, out var pid) ||
			!values.TryGetValue("started", out var startedText) || !DateTimeOffset.TryParse(startedText, out var started))
		{
			error = "instance record is missing instance, pid, or started.";
			return false;
		}

		record = new InstanceRecord
		{
			InstanceId = instance,
			LabPid = pid,
			LabStarted = started,
			Port = values.TryGetValue("port", out var portText) && int.TryParse(portText, out var port) ? port : 0,
		};

		for (var i = 0; ; i++)
		{
			if (!values.TryGetValue($"child.{i}.device", out var device))
				break;

			values.TryGetValue($"child.{i}.pid", out var childPidText);
			values.TryGetValue($"child.{i}.started", out var childStartedText);
			values.TryGetValue($"child.{i}.qmp", out var qmp);
			values.TryGetValue($"child.{i}.pidfile", out var pidFile);

			record.Children.Add(new ChildEntry(
				device,
				int.TryParse(childPidText, out var childPid) ? childPid : 0,
				DateTimeOffset.TryParse(childStartedText, out var childStarted) ? childStarted : default,
				string.IsNullOrEmpty(qmp) ? null : qmp,
				string.IsNullOrEmpty(pidFile) ? null : pidFile));
		}

		return true;
	}
}
