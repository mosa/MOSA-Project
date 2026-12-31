// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Pipeline;

/// <summary>
/// One item of specification or manifest content: a key-value pair or a command.
/// </summary>
public abstract record ContainerItem;

/// <summary>
/// A key=value pair. Keys are case-insensitive throughout the pipeline.
/// </summary>
public sealed record KeyValueItem(string Key, string Value) : ContainerItem;

/// <summary>
/// A container holding a stage's content as three ordered sets — the
/// key-value pairs, the commands, and the files — each keeping its own
/// order. The manifest of the container is the record of its adds: the
/// pairs first, then the commands, with a blank line between the groups.
/// </summary>
public sealed class VirtualContainer
{
	private readonly List<KeyValueItem> keyValues = new();
	private readonly List<Command> commands = new();
	private readonly List<VirtualFile> files = new();

	public IEnumerable<KeyValueItem> KeyValues => keyValues;

	public IEnumerable<Command> Commands => commands;

	public IEnumerable<VirtualFile> Files => files;

	/// <summary>
	/// Adds a key-value pair. When the key is already present (compared
	/// case-insensitively), the later value replaces the earlier one in place.
	/// </summary>
	public void Add(string key, string value)
	{
		ArgumentException.ThrowIfNullOrEmpty(key);
		ArgumentNullException.ThrowIfNull(value);

		for (var index = 0; index < keyValues.Count; index++)
		{
			if (string.Equals(keyValues[index].Key, key, StringComparison.OrdinalIgnoreCase))
			{
				keyValues[index] = new KeyValueItem(keyValues[index].Key, value);
				return;
			}
		}

		keyValues.Add(new KeyValueItem(key, value));
	}

	public void Add(Command command)
	{
		ArgumentNullException.ThrowIfNull(command);

		commands.Add(command);
	}

	public void Add(VirtualFile file)
	{
		ArgumentNullException.ThrowIfNull(file);

		files.Add(file);
	}

	/// <summary>
	/// Bulk-adds another container's content, set by set, each set in its own order.
	/// </summary>
	public void CopyFrom(VirtualContainer source)
	{
		ArgumentNullException.ThrowIfNull(source);

		foreach (var pair in source.keyValues)
			Add(pair.Key, pair.Value);

		foreach (var command in source.commands)
			Add(command);

		foreach (var file in source.files)
			Add(file);
	}

	/// <summary>
	/// Returns the value of a pair, or null when the key is absent. Keys are case-insensitive.
	/// </summary>
	public string GetValue(string key)
	{
		ArgumentException.ThrowIfNullOrEmpty(key);

		foreach (var pair in keyValues)
		{
			if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
				return pair.Value;
		}

		return null;
	}

	/// <summary>
	/// Returns the file with the given name, or null when absent. Names are
	/// compared case-insensitively, with either path separator.
	/// </summary>
	public VirtualFile GetFile(string name)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);

		foreach (var file in files)
		{
			if (NamesEqual(file.Name, name))
				return file;
		}

		return null;
	}

	internal void MarkReferencedMetadata(IEnumerable<MetadataCommand> metadataCommands)
	{
		foreach (var command in metadataCommands)
		{
			var index = files.FindIndex(file => NamesEqual(file.Name, command.FileName));

			if (index < 0)
				throw new InvalidOperationException($"The metadata file '{command.FileName}' is not in the container.");

			files[index] = files[index].AsMetadata();
		}
	}

	internal void MarkManifestMetadata()
	{
		foreach (var name in new[] { "kernel-manifest.txt", "system-manifest.txt", "image-manifest.txt" })
		{
			var manifest = GetFile(name);

			if (manifest == null)
				continue;

			MarkReferencedMetadata([new MetadataCommand(name)]);

			using var stream = manifest.OpenRead();
			using var reader = new StreamReader(stream);
			var content = FromManifestText(reader.ReadToEnd());

			MarkReferencedMetadata(content.Commands.OfType<MetadataCommand>());
		}
	}

	/// <summary>
	/// Removes all commands. The build handler uses this to replace the
	/// requested layout with the layout as built (pipeline specification §8.6).
	/// </summary>
	public void ClearCommands() => commands.Clear();

	/// <summary>
	/// Serializes the container as manifest text: the key-value pairs first,
	/// then the commands, with a blank line between the two groups.
	/// </summary>
	public string ToManifestText()
	{
		var items = new List<ContainerItem>();

		foreach (var pair in keyValues)
			items.Add(pair);

		if (keyValues.Count > 0 && commands.Count > 0)
			items.Add(null); // blank line between the groups

		foreach (var command in commands)
			items.Add(new CommandItem(command));

		return SpecificationText.Write(items);
	}

	/// <summary>
	/// Builds a container from manifest or specification text. The text
	/// carries the pairs and the commands; files cannot come from text.
	/// </summary>
	public static VirtualContainer FromManifestText(string text)
	{
		var container = new VirtualContainer();

		foreach (var item in SpecificationText.Parse(text))
		{
			switch (item)
			{
				case KeyValueItem pair:
					container.Add(pair.Key, pair.Value);
					break;

				case CommandItem commandItem:
					container.Add(commandItem.Command);
					break;
			}
		}

		return container;
	}

	internal static bool NamesEqual(string first, string second)
		=> string.Equals(NormalizeName(first), NormalizeName(second), StringComparison.OrdinalIgnoreCase);

	internal static string NormalizeName(string name) => name.Replace('/', '\\');
}
