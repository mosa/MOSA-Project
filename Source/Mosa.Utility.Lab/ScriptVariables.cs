// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Globalization;
using System.Text;

namespace Mosa.Utility.Lab;

public sealed class ScriptVariables
{
	private static readonly HashSet<string> Globals = new HashSet<string>(StringComparer.Ordinal)
	{
		"home", "scriptdir", "instance", "port", "sequence", "random-mac", "date", "time",
	};

	private readonly LabHost host;
	private readonly string scriptDirectory;
	private readonly Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
	private readonly HashSet<string> passed = new HashSet<string>(StringComparer.Ordinal);
	private readonly HashSet<string> generatedMacs = new HashSet<string>(StringComparer.Ordinal);
	private readonly Func<int> nextMacSuffix;
	private long sequence = 1;

	public ScriptVariables(LabHost host, string path, IReadOnlyDictionary<string, string> passedIn = null)
		: this(host, path, passedIn, () => Random.Shared.Next(0x1000000))
	{
	}

	internal ScriptVariables(LabHost host, string path, IReadOnlyDictionary<string, string> passedIn, Func<int> nextMacSuffix)
	{
		this.host = host;
		this.nextMacSuffix = nextMacSuffix;
		scriptDirectory = Path.GetDirectoryName(Path.GetFullPath(path));

		if (passedIn == null)
			return;

		foreach (var pair in passedIn)
		{
			if (!IsUserName(pair.Key) || pair.Value == null)
				throw new LabException("bad-value", $"Invalid passed-in variable {pair.Key}.");

			values.Add(pair.Key, pair.Value);
			passed.Add(pair.Key);
		}
	}

	private static bool IsNameChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '_';

	public static bool IsUserName(string name)
		=> !string.IsNullOrEmpty(name) && char.IsAsciiLetter(name[0]) && name.All(IsNameChar) && !Globals.Contains(name);

	public bool TryAssignment(string line)
	{
		if (line.Length < 2 || line[0] != '@' || !char.IsAsciiLetter(line[1]))
			return false;

		var end = 2;

		while (end < line.Length && IsNameChar(line[end]))
			end++;

		var equals = end;

		while (equals < line.Length && char.IsWhiteSpace(line[equals]))
			equals++;

		if (equals == line.Length || line[equals] != '=')
			return false;

		var name = line[1..end];

		if (Globals.Contains(name))
			throw new LabException("bad-value", $"global variable @{name} is read-only.");

		var value = Expand(line[(equals + 1)..].Trim());

		if (!passed.Contains(name))
			values[name] = value;

		return true;
	}

	public string Expand(string line)
	{
		var result = new StringBuilder();

		for (var i = 0; i < line.Length; i++)
		{
			if (line[i] != '@')
			{
				result.Append(line[i]);
				continue;
			}

			if (i + 1 < line.Length && line[i + 1] == '@')
			{
				result.Append('@');
				i++;
				continue;
			}

			if (i + 1 == line.Length || !char.IsAsciiLetter(line[i + 1]))
			{
				result.Append('@');
				continue;
			}

			var start = ++i;

			while (i + 1 < line.Length && IsNameChar(line[i + 1]))
				i++;

			var name = line[start..(i + 1)];
			result.Append(Resolve(name));
		}

		return result.ToString();
	}

	private string Resolve(string name)
	{
		return name switch
		{
			"home" => host.Options.Home,
			"scriptdir" => scriptDirectory,
			"instance" => host.InstanceId,
			"port" => host.BoundPort.ToString(CultureInfo.InvariantCulture),
			"sequence" => (sequence++).ToString(CultureInfo.InvariantCulture),
			"random-mac" => RandomMac(),
			"date" => DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
			"time" => DateTime.Now.ToString("HH-mm-ss", CultureInfo.InvariantCulture),
			_ => values.TryGetValue(name, out var value) ? value : throw new LabException("bad-value", $"undefined variable @{name}."),
		};
	}

	private string RandomMac()
	{
		if (generatedMacs.Count >= 0x1000000)
			throw new LabException("no-mac-available", "No random QEMU MAC remains for this script.");

		while (true)
		{
			var suffix = nextMacSuffix();
			var mac = $"52-54-00-{suffix >> 16:x2}-{(suffix >> 8) & 255:x2}-{suffix & 255:x2}";

			if (host.Devices.Find(mac) == null && generatedMacs.Add(mac))
				return mac;
		}
	}
}
