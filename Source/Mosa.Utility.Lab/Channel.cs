// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

// The wire codec (protocol 1.2/1.4): command lines are words
// separated by spaces; a value containing spaces or quotes is
// double-quoted with \" and \\ escapes. Data blocks are announced
// by a header line, counted in bytes, and closed by an end line.
public static class Channel
{
	public static List<string> Split(string line) => Split(line, false);

	public static List<string> SplitCommand(string line) => Split(line, true);

	private static List<string> Split(string line, bool commandLine)
	{
		var tokens = new List<string>();
		var current = new System.Text.StringBuilder();
		var inQuotes = false;
		var hasToken = false;

		for (var i = 0; i < line.Length; i++)
		{
			var c = line[i];

			if (commandLine && !inQuotes && !hasToken && current.Length == 0 && !char.IsWhiteSpace(c))
			{
				// Only a leading device= belongs to a verbatim command's header.
				if (tokens.Count > 0 && tokens[0] is "send" or "boot-options" or "qmp"
					&& !(tokens.Count == 1 && line.AsSpan(i).StartsWith("device=", StringComparison.Ordinal)))
				{
					tokens.Add(line[i..]);
					return tokens;
				}
			}

			if (commandLine && !inQuotes && c == '#' && (i == 0 || char.IsWhiteSpace(line[i - 1])))
				break;

			if (inQuotes)
			{
				if (c == '\\' && i + 1 < line.Length && (line[i + 1] == '"' || line[i + 1] == '\\'))
				{
					current.Append(line[i + 1]);
					i++;
				}
				else if (c == '"')
				{
					inQuotes = false;
				}
				else
				{
					current.Append(c);
				}
			}
			else if (c == '"')
			{
				inQuotes = true;
				hasToken = true;
			}
			else if (commandLine ? char.IsWhiteSpace(c) : c is ' ' or '\t')
			{
				if (hasToken || current.Length > 0)
				{
					tokens.Add(current.ToString());
					current.Clear();
					hasToken = false;
				}
			}
			else
			{
				current.Append(c);
				hasToken = true;
			}
		}

		if (inQuotes)
			throw new LabException("bad-command", "Unterminated quote in the line.");

		if (hasToken || current.Length > 0)
			tokens.Add(current.ToString());

		return tokens;
	}

	public static string Quote(string value)
	{
		if (value.Length > 0 && value.IndexOfAny(new[] { ' ', '"', '\\', '\t' }) < 0)
			return value;

		return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
	}

	// Splits tokens into key=value pairs and bare words. A token is
	// a pair when it contains '=' with a non-empty key.
	public static void ParsePairs(IReadOnlyList<string> tokens, int start, Dictionary<string, string> pairs, List<string> bare)
	{
		for (var i = start; i < tokens.Count; i++)
		{
			var token = tokens[i];
			var split = token.IndexOf('=');

			if (split > 0)
				pairs[token[..split]] = token[(split + 1)..];
			else
				bare.Add(token);
		}
	}

	public static string DataHeader(string kind, string device, string run, string format, long bytes, string name = null)
	{
		var header = $"--- data kind={kind}";

		if (device != null)
			header += $" device={device}";

		if (run != null)
			header += $" run={run}";

		if (format != null)
			header += $" format={format}";

		if (name != null)
			header += $" name={Quote(name)}";

		return header + $" bytes={bytes}";
	}

	public const string DataEnd = "--- end data";
}
