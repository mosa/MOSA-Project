// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;

namespace Mosa.Utility.Composer;

/// <summary>
/// One item of specification or manifest content: a name-value pair or a command.
/// </summary>
public abstract record ContainerItem;

/// <summary>
/// A name=value pair. Names are case-insensitive throughout. A pair
/// carries the comment of the line it was parsed from, if any
/// (Composer specification §3.1).
/// </summary>
public sealed record NameValueItem(string Name, string Value, string Comment = null) : ContainerItem;

/// <summary>
/// The one container of a Composer run, owned by the caller: it holds
/// three ordered sets — the name-value pairs, the commands, and the
/// files — each keeping its own order, and every stage manipulates the
/// same container in place. A manifest is what is in the container:
/// its name-value pairs and commands, serialized as text.
/// </summary>
public sealed class VirtualContainer
{
	private readonly List<NameValueItem> nameValues = new();
	private readonly List<Command> commands = new();
	private readonly List<VirtualFile> files = new();

	public IEnumerable<NameValueItem> NameValues => nameValues;

	public IEnumerable<Command> Commands => commands;

	public IEnumerable<VirtualFile> Files => files;

	/// <summary>
	/// Adds a name-value pair. When the name is already present (compared
	/// case-insensitively), the later pair replaces the earlier one in place.
	/// </summary>
	public void Add(string name, string value, string comment = null)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);
		ArgumentNullException.ThrowIfNull(value);

		for (var index = 0; index < nameValues.Count; index++)
		{
			if (string.Equals(nameValues[index].Name, name, StringComparison.OrdinalIgnoreCase))
			{
				nameValues[index] = new NameValueItem(nameValues[index].Name, value, comment);
				return;
			}
		}

		nameValues.Add(new NameValueItem(name, value, comment));
	}

	/// <summary>
	/// Adds a name-value pair as the first pair, replacing any pair of
	/// the same name wherever it stood. The Image Builder's package
	/// manifest leads with its image= pair this way (§8.6).
	/// </summary>
	public void AddFirst(string name, string value, string comment = null)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);
		ArgumentNullException.ThrowIfNull(value);

		RemoveNameValue(name);
		nameValues.Insert(0, new NameValueItem(name, value, comment));
	}

	/// <summary>
	/// Removes the pair with the given name, if one is present. Names are
	/// case-insensitive. Returns whether a pair was removed.
	/// </summary>
	public bool RemoveNameValue(string name)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);

		for (var index = 0; index < nameValues.Count; index++)
		{
			if (string.Equals(nameValues[index].Name, name, StringComparison.OrdinalIgnoreCase))
			{
				nameValues.RemoveAt(index);
				return true;
			}
		}

		return false;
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
	/// Removes every file with the given name. Names are compared
	/// case-insensitively, with either path separator. Returns whether
	/// any file was removed.
	/// </summary>
	public bool RemoveFile(string name)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);

		return files.RemoveAll(file => NamesEqual(file.Name, name)) > 0;
	}

	/// <summary>
	/// Bulk-adds another container's content, set by set, each set in its
	/// own order. This is how a package's contents are imported into the
	/// caller's container.
	/// </summary>
	public void CopyFrom(VirtualContainer source)
	{
		ArgumentNullException.ThrowIfNull(source);

		foreach (var pair in source.nameValues)
			Add(pair.Name, pair.Value, pair.Comment);

		foreach (var command in source.commands)
			Add(command);

		foreach (var file in source.files)
			Add(file);
	}

	/// <summary>
	/// Returns the value of a pair, or null when the name is absent. Names are case-insensitive.
	/// </summary>
	public string GetValue(string name)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);

		foreach (var pair in nameValues)
		{
			if (string.Equals(pair.Name, name, StringComparison.OrdinalIgnoreCase))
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
		foreach (var specification in files.Where(file => IsPackageSpecificationName(file.Name)).ToList())
		{
			MarkReferencedMetadata([new MetadataCommand(specification.Name)]);

			using var stream = specification.OpenRead();
			using var reader = new StreamReader(stream);
			var content = FromManifestText(reader.ReadToEnd());

			MarkReferencedMetadata(content.Commands.OfType<MetadataCommand>());
		}
	}

	internal int NextPackageSpecificationNumber()
	{
		var number = 1;

		while (GetFile($"package-specification-{number}.txt") != null)
			number++;

		return number;
	}

	internal VirtualFile CarryPackageSpecificationForward()
	{
		var specification = GetFile(VirtualPackage.PackageSpecificationName);

		if (specification == null)
			return null;

		var name = $"package-specification-{NextPackageSpecificationNumber()}.txt";
		RemoveFile(VirtualPackage.PackageSpecificationName);
		var carried = VirtualFile.FromStream(name, specification.OpenRead).AsMetadata();
		Add(carried);

		return carried;
	}

	internal static bool IsPackageSpecificationName(string name)
		=> NamesEqual(name, VirtualPackage.PackageSpecificationName)
			|| TryGetCarriedSpecificationNumber(name, out _);

	internal static bool TryGetCarriedSpecificationNumber(string name, out int number)
	{
		const string prefix = "package-specification-";
		const string suffix = ".txt";

		number = 0;

		return name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
			&& name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
			&& int.TryParse(name.AsSpan(prefix.Length, name.Length - prefix.Length - suffix.Length), out number)
			&& number > 0;
	}

	/// <summary>
	/// Removes all commands. The build handler uses this to replace the
	/// requested layout with the layout as built (Composer specification §8.6).
	/// </summary>
	public void ClearCommands() => commands.Clear();

	/// <summary>
	/// Serializes the container as manifest text: the name-value pairs first,
	/// then the commands, with a blank line between the two groups.
	/// </summary>
	public string ToManifestText()
	{
		var items = new List<ContainerItem>();

		foreach (var pair in nameValues)
			items.Add(pair);

		if (nameValues.Count > 0 && commands.Count > 0)
			items.Add(null); // blank line between the groups

		foreach (var command in commands)
			items.Add(new CommandItem(command));

		return SpecificationText.Write(items);
	}

	/// <summary>
	/// Creates the manifest of the container's current contents — the
	/// pairs and commands, serialized — and puts it into the container
	/// as a metadata file of the given name, replacing any earlier file
	/// of the same name. A manifest is created when it is needed: when
	/// an artifact is persisted. Returns the manifest file.
	/// </summary>
	public VirtualFile CreateManifest(string name)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);

		var text = ToManifestText();

		RemoveFile(name);

		var manifest = VirtualFile.FromBytes(name, Encoding.UTF8.GetBytes(text)).AsMetadata();
		Add(manifest);

		return manifest;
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
				case NameValueItem pair:
					container.Add(pair.Name, pair.Value, pair.Comment);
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
