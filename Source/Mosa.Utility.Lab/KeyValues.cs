// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

// The one parser for every key=value text file the lab owns
// (lab.txt, instance.txt, device.txt): '#' comments, blank lines,
// key=value with the first '=' splitting. A malformed line or a
// duplicate key is an error with its line number, never a guess.
internal static class KeyValues
{
	public static bool TryParse(string text, out Dictionary<string, string> values, out string error)
	{
		values = new Dictionary<string, string>(StringComparer.Ordinal);
		error = null;

		var lines = text.Split('\n');

		for (var i = 0; i < lines.Length; i++)
		{
			var line = lines[i].Trim();

			if (line.Length == 0 || line.StartsWith('#'))
				continue;

			var split = line.IndexOf('=');

			if (split <= 0)
			{
				error = $"line {i + 1}: expected key=value, got \"{line}\".";
				return false;
			}

			var key = line[..split].Trim();
			var value = line[(split + 1)..].Trim();

			if (!values.TryAdd(key, value))
			{
				error = $"line {i + 1}: duplicate key \"{key}\".";
				return false;
			}
		}

		return true;
	}

	public static string Format(IEnumerable<KeyValuePair<string, string>> values)
	{
		var builder = new System.Text.StringBuilder();

		foreach (var pair in values)
			builder.Append(pair.Key).Append('=').Append(pair.Value).Append('\n');

		return builder.ToString();
	}
}
