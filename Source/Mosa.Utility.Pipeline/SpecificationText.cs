// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Pipeline;

/// <summary>
/// The text format support shared by every specification and manifest in
/// the pipeline (pipeline specification §3.1): '#' comments start only at
/// a token boundary, keys are case-insensitive, a key=value line splits on
/// the first '=', there is no escape mechanism, and 'attribute' may be
/// shortened to 'attrib'. A null item in a written sequence is a blank line.
/// </summary>
public static class SpecificationText
{
	public static IReadOnlyList<ContainerItem> Parse(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		var items = new List<ContainerItem>();

		foreach (var line in SplitLines(text))
		{
			if (TryParseCommand(line, out var command))
			{
				items.Add(new CommandItem(command));
			}
			else if (TryParsePair(line, out var pair))
			{
				items.Add(pair);
			}
			else if (!string.IsNullOrWhiteSpace(StripComment(line)))
			{
				throw new FormatException($"The line is neither a key=value pair nor a command: '{line.Trim()}'");
			}
		}

		return items;
	}

	public static string Write(IEnumerable<ContainerItem> items)
	{
		ArgumentNullException.ThrowIfNull(items);

		var lines = new List<string>();

		foreach (var item in items)
		{
			lines.Add(item switch
			{
				null => string.Empty,
				KeyValueItem pair => pair.Key + "=" + pair.Value,
				CommandItem commandItem => FormatCommand(commandItem.Command),
				_ => throw new ArgumentException($"Unsupported container item: {item.GetType().Name}", nameof(items))
			});
		}

		return lines.Count == 0 ? string.Empty : string.Join("\n", lines) + "\n";
	}

	public static bool TryParseCommand(string line, out Command command)
	{
		command = null;

		var tokens = Tokenize(StripComment(line ?? string.Empty));

		if (tokens.Count == 0)
			return false;

		switch (tokens[0].ToLowerInvariant())
		{
			case "file":
				if (tokens.Count is < 2 or > 3)
					throw new FormatException($"The file command takes a source and an optional target: '{line.Trim()}'");

				command = new FileCommand(tokens[1], tokens.Count > 2 ? tokens[2] : null);
				return true;

			case "mkdir":
				if (tokens.Count != 2)
					throw new FormatException($"The mkdir command takes one path: '{line.Trim()}'");

				command = new MkdirCommand(tokens[1]);
				return true;

			case "attribute":
			case "attrib":
				if (tokens.Count != 3)
					throw new FormatException($"The attribute command takes an attribute and a path: '{line.Trim()}'");

				command = new AttribCommand(tokens[1], tokens[2]);
				return true;

			case "select":
				if (tokens.Count != 2)
					throw new FormatException($"The select command takes one partition name: '{line.Trim()}'");

				command = new SelectCommand(tokens[1]);
				return true;

			case "metadata":
				if (tokens.Count != 2)
					throw new FormatException($"The metadata command takes one file name: '{line.Trim()}'");

				command = new MetadataCommand(tokens[1]);
				return true;

			default:
				return false;
		}
	}

	public static bool TryParsePair(string line, out KeyValueItem pair)
	{
		pair = null;

		var cleaned = StripComment(line ?? string.Empty).Trim();
		var separator = cleaned.IndexOf('=');

		if (separator <= 0)
			return false;

		var key = cleaned[..separator].Trim();

		if (key.Length == 0)
			return false;

		pair = new KeyValueItem(key, cleaned[(separator + 1)..].Trim());
		return true;
	}

	public static string FormatCommand(Command command)
	{
		ArgumentNullException.ThrowIfNull(command);

		return command switch
		{
			FileCommand file => "file " + Quote(file.Source) + (file.Target != null ? " " + Quote(file.Target) : string.Empty),
			AttribCommand attrib => "attribute " + attrib.Attribute + " " + Quote(attrib.Path),
			MkdirCommand mkdir => "mkdir " + Quote(mkdir.Path),
			SelectCommand select => "select " + Quote(select.Partition),
			MetadataCommand metadata => "metadata " + Quote(metadata.FileName),
			_ => throw new ArgumentException($"Unsupported command: {command.GetType().Name}", nameof(command))
		};
	}

	/// <summary>
	/// Removes a trailing comment. A '#' starts a comment only at a token
	/// boundary — at the start of the line or preceded by whitespace — and
	/// never inside a quoted parameter, so a filename may contain '#'.
	/// </summary>
	public static string StripComment(string line)
	{
		var inQuotes = false;

		for (var index = 0; index < line.Length; index++)
		{
			var current = line[index];

			if (current == '"')
			{
				inQuotes = !inQuotes;
			}
			else if (current == '#' && !inQuotes && (index == 0 || line[index - 1] is ' ' or '\t'))
			{
				return line[..index];
			}
		}

		return line;
	}

	/// <summary>
	/// Splits a line into space- or tab-separated tokens. A double-quoted
	/// span is one token; the quotes are removed. There is no escape mechanism.
	/// </summary>
	public static IReadOnlyList<string> Tokenize(string line)
	{
		var tokens = new List<string>();
		var current = new List<char>();
		var inQuotes = false;
		var started = false;

		foreach (var character in line)
		{
			if (character == '"')
			{
				inQuotes = !inQuotes;
				started = true;
			}
			else if ((character is ' ' or '\t') && !inQuotes)
			{
				if (started)
				{
					tokens.Add(new string(current.ToArray()));
					current.Clear();
					started = false;
				}
			}
			else
			{
				current.Add(character);
				started = true;
			}
		}

		if (started)
			tokens.Add(new string(current.ToArray()));

		return tokens;
	}

	private static string Quote(string token)
		=> token.Contains(' ') || token.Contains('\t') ? "\"" + token + "\"" : token;

	private static IEnumerable<string> SplitLines(string text)
	{
		foreach (var line in text.Split('\n'))
			yield return line.TrimEnd('\r');
	}
}
