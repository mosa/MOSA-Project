// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Composer;

/// <summary>
/// The text format support shared by every specification and manifest:
/// '#' comments start only at a token boundary, names are case-insensitive,
/// a name=value line splits on the first '=', there is no escape mechanism,
/// and 'attribute' may be shortened to 'attrib' (Composer specification
/// §3.1). A comment that trails a line is part of that line's item: it is
/// captured onto the item when parsing and written back when serializing,
/// so comments round-trip. A null item in a written sequence is a blank line.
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
				throw new FormatException($"The line is neither a name=value pair nor a command: '{line.Trim()}'");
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
				NameValueItem pair => pair.Name + "=" + pair.Value + CommentSuffix(pair.Comment),
				CommandItem commandItem => FormatCommand(commandItem.Command) + CommentSuffix(commandItem.Command.Comment),
				_ => throw new ArgumentException($"Unsupported container item: {item.GetType().Name}", nameof(items))
			});
		}

		return lines.Count == 0 ? string.Empty : string.Join("\n", lines) + "\n";
	}

	public static bool TryParseCommand(string line, out Command command)
	{
		command = null;

		var comment = ExtractComment(line ?? string.Empty);
		var tokens = Tokenize(StripComment(line ?? string.Empty));

		if (tokens.Count == 0)
			return false;

		switch (tokens[0].ToLowerInvariant())
		{
			case "file":
				command = ParseFileCommand(line, tokens) with { Comment = comment };
				return true;

			case "mkdir":
				if (tokens.Count != 2)
					throw new FormatException($"The mkdir command takes one path: '{line.Trim()}'");

				command = new MkdirCommand(tokens[1]) with { Comment = comment };
				return true;

			case "attribute":
			case "attrib":
				if (tokens.Count != 3)
					throw new FormatException($"The attribute command takes an attribute and a path: '{line.Trim()}'");

				command = new AttribCommand(tokens[1], tokens[2]) with { Comment = comment };
				return true;

			case "select":
				if (tokens.Count != 2)
					throw new FormatException($"The select command takes one partition number: '{line.Trim()}'");

				if (!int.TryParse(tokens[1], out var partition) || partition < 0)
					throw new FormatException($"The select command's partition '{tokens[1]}' is not valid: a partition number is expected, as in 'select 0': '{line.Trim()}'");

				command = new SelectCommand(partition) with { Comment = comment };
				return true;

			case "metadata":
				if (tokens.Count != 2)
					throw new FormatException($"The metadata command takes one file name: '{line.Trim()}'");

				command = new MetadataCommand(tokens[1]) with { Comment = comment };
				return true;

			default:
				return false;
		}
	}

	public static bool TryParsePair(string line, out NameValueItem pair)
	{
		pair = null;

		var cleaned = StripComment(line ?? string.Empty).Trim();
		var separator = cleaned.IndexOf('=');

		if (separator <= 0)
			return false;

		var name = cleaned[..separator].Trim();

		if (name.Length == 0)
			return false;

		pair = new NameValueItem(name, cleaned[(separator + 1)..].Trim(), ExtractComment(line ?? string.Empty));
		return true;
	}

	public static string FormatCommand(Command command)
	{
		ArgumentNullException.ThrowIfNull(command);

		return command switch
		{
			FileCommand file => "file " + (file.Partition != null ? $"[{file.Partition.Value}] " : string.Empty) + Quote(file.Source) + (file.Target != null ? " " + Quote(file.Target) : string.Empty),
			AttribCommand attrib => "attribute " + attrib.Attribute + " " + Quote(attrib.Path),
			MkdirCommand mkdir => "mkdir " + Quote(mkdir.Path),
			SelectCommand select => "select " + select.Partition,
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
		var start = FindCommentStart(line);

		return start < 0 ? line : line[..start];
	}

	/// <summary>
	/// Returns the text of a line's trailing comment (without the '#'),
	/// or null when the line has none. The comment starts under the same
	/// rule as <see cref="StripComment"/>.
	/// </summary>
	public static string ExtractComment(string line)
	{
		var start = FindCommentStart(line ?? string.Empty);

		if (start < 0)
			return null;

		var comment = line[(start + 1)..].Trim();

		return comment.Length == 0 ? null : comment;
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

	private static FileCommand ParseFileCommand(string line, IReadOnlyList<string> tokens)
	{
		var next = 1;
		int? partition = null;

		if (tokens.Count > 1 && tokens[1].StartsWith('['))
		{
			var bracket = tokens[1];

			if (bracket.Length < 3 || !bracket.EndsWith(']')
				|| !int.TryParse(bracket[1..^1], out var number) || number < 0)
				throw new FormatException($"The file command's partition '{bracket}' is not valid: a partition number in brackets is expected, as in 'file [0] ...': '{line.Trim()}'");

			partition = number;
			next = 2;
		}

		if (tokens.Count - next is < 1 or > 2)
			throw new FormatException($"The file command takes a source and an optional target: '{line.Trim()}'");

		return new FileCommand(tokens[next], tokens.Count - next > 1 ? tokens[next + 1] : null, partition);
	}

	private static int FindCommentStart(string line)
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
				return index;
			}
		}

		return -1;
	}

	private static string CommentSuffix(string comment)
		=> string.IsNullOrEmpty(comment) ? string.Empty : " # " + comment;

	private static string Quote(string token)
		=> token.Contains(' ') || token.Contains('\t') ? "\"" + token + "\"" : token;

	private static IEnumerable<string> SplitLines(string text)
	{
		foreach (var line in text.Split('\n'))
			yield return line.TrimEnd('\r');
	}
}
