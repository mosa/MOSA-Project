// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Composer.Image;

/// <summary>
/// The resolved files, explicit folders, complete folder inventory, and
/// directory attributes for the image build.
/// </summary>
internal sealed class PlacementResult
{
	public List<ResolvedFile> Files { get; } = new();

	public List<string> Folders { get; } = new();

	public List<string> AllFolders { get; } = new();

	public Dictionary<string, FatAttributes> FolderAttributes { get; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Resolves the final file layout of a container (Composer
/// specification §8 step 4): the kernel goes to the root of the
/// partition as-is; the file commands place the rest — where two
/// entries name the same target, the later one wins and the target is
/// written exactly once. Targets are compared case-insensitively.
/// </summary>
internal static class FilePlacement
{
	public static PlacementResult Resolve(VirtualContainer container)
	{
		var result = new PlacementResult();
		var indexByTarget = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		var attributes = new Dictionary<string, FatAttributes>(StringComparer.OrdinalIgnoreCase);
		var folderAttributes = new Dictionary<string, FatAttributes>(StringComparer.OrdinalIgnoreCase);
		var explicitFolders = new List<string>();
		var explicitFolderSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		var folderSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		var attributeCommands = new List<AttribCommand>();

		void Place(string target, VirtualFile file)
		{
			if (file.IsMetadata)
				throw new InvalidOperationException($"The metadata file '{file.Name}' cannot be placed on the image.");

			target = VirtualContainer.NormalizeName(target).TrimStart('\\');

			if (indexByTarget.TryGetValue(target, out var index))
			{
				// The later entry wins: the earlier one is ignored.
				result.Files[index] = new ResolvedFile(target, file, FatAttributes.None);
			}
			else
			{
				indexByTarget[target] = result.Files.Count;
				result.Files.Add(new ResolvedFile(target, file, FatAttributes.None));
			}
		}

		var kernelName = container.GetValue("kernel");

		if (kernelName != null)
		{
			var kernel = container.GetFile(kernelName)
				?? throw new InvalidOperationException($"The kernel file '{kernelName}' named by the kernel= pair is not in the container.");

			Place(kernelName, kernel);
		}

		foreach (var command in container.Commands)
		{
			switch (command)
			{
				case FileCommand fileCommand:
					if (fileCommand.Partition is int target && target != 0)
						throw new NotSupportedException($"The file command places '{fileCommand.Source}' in partition {target}: the first build builds a single partition (partition 0) only.");

					PlaceFileCommand(container, fileCommand, Place);
					break;

				case SelectCommand selectCommand:
					if (selectCommand.Partition != 0)
						throw new NotSupportedException($"The select command selects partition {selectCommand.Partition}: the first build builds a single partition (partition 0) only.");

					break;

				case MkdirCommand mkdirCommand:
					var folder = VirtualContainer.NormalizeName(mkdirCommand.Path).Trim('\\');

					if (folder.Length > 0 && explicitFolderSet.Add(folder))
					{
						explicitFolders.Add(folder);
						result.Folders.Add(folder);
					}

					break;

				case AttribCommand attribCommand:
					attributeCommands.Add(attribCommand);
					break;

					// MetadataCommand: names a package file, not an image file.
			}
		}

		void AddFolder(string path)
		{
			path = VirtualContainer.NormalizeName(path).Trim('\\');

			if (path.Length == 0)
				return;

			var parent = DirectoryOf(path);

			if (parent.Length > 0)
				AddFolder(parent);

			if (folderSet.Add(path))
				result.AllFolders.Add(path);
		}

		foreach (var folder in explicitFolders)
			AddFolder(folder);

		foreach (var file in result.Files)
			AddFolder(DirectoryOf(file.TargetPath));

		foreach (var command in attributeCommands)
		{
			var target = VirtualContainer.NormalizeName(command.Path).Trim('\\');
			var attribute = ParseAttribute(command.Attribute);

			if (indexByTarget.ContainsKey(target))
			{
				attributes.TryGetValue(target, out var existing);
				attributes[target] = existing | attribute;
			}
			else if (folderSet.Contains(target))
			{
				folderAttributes.TryGetValue(target, out var existing);
				folderAttributes[target] = existing | attribute;
			}
		}

		for (var index = 0; index < result.Files.Count; index++)
		{
			if (attributes.TryGetValue(result.Files[index].TargetPath, out var fileAttributes))
				result.Files[index] = result.Files[index] with { Attributes = fileAttributes };
		}

		foreach (var pair in folderAttributes)
			result.FolderAttributes.Add(pair.Key, pair.Value);

		return result;
	}

	private static void PlaceFileCommand(VirtualContainer container, FileCommand command, Action<string, VirtualFile> place)
	{
		if (VirtualPackage.ContainsWildcard(command.Source))
		{
			// A pattern matches files in the container; the target names a
			// folder and each matched file lands in it under its own name.
			// A pattern that matches nothing is silently skipped (§8.2).
			var folder = command.Target ?? DirectoryOf(command.Source);

			foreach (var file in container.Files)
			{
				if (!file.IsMetadata && WildcardMatch(command.Source, file.Name))
					place(folder.Length == 0 ? BaseName(file.Name) : folder + "\\" + BaseName(file.Name), file);
			}

			return;
		}

		var source = container.GetFile(command.Source)
			?? throw new InvalidOperationException($"The file command names '{command.Source}', which is not in the container.");

		place(command.Target ?? command.Source, source);
	}

	internal static FatAttributes ParseAttribute(string attribute)
		=> attribute.ToLowerInvariant() switch
		{
			"read-only" => FatAttributes.ReadOnly,
			"hidden" => FatAttributes.Hidden,
			"system" => FatAttributes.System,
			"archive" => FatAttributes.Archive,
			_ => throw new FormatException($"The attribute '{attribute}' is not valid: read-only, hidden, system, or archive is expected.")
		};

	internal static bool WildcardMatch(string pattern, string name)
	{
		pattern = VirtualContainer.NormalizeName(pattern);
		name = VirtualContainer.NormalizeName(name);

		// Iterative glob match: '*' spans any run (including separators),
		// '?' matches exactly one character. Case-insensitive.
		var p = 0;
		var n = 0;
		var starPattern = -1;
		var starName = -1;

		while (n < name.Length)
		{
			if (p < pattern.Length && (pattern[p] == '?' || char.ToUpperInvariant(pattern[p]) == char.ToUpperInvariant(name[n])))
			{
				p++;
				n++;
			}
			else if (p < pattern.Length && pattern[p] == '*')
			{
				starPattern = p++;
				starName = n;
			}
			else if (starPattern >= 0)
			{
				p = starPattern + 1;
				n = ++starName;
			}
			else
			{
				return false;
			}
		}

		while (p < pattern.Length && pattern[p] == '*')
			p++;

		return p == pattern.Length;
	}

	private static string DirectoryOf(string path)
	{
		path = VirtualContainer.NormalizeName(path);
		var separator = path.LastIndexOf('\\');

		return separator < 0 ? string.Empty : path[..separator];
	}

	private static string BaseName(string path)
	{
		path = VirtualContainer.NormalizeName(path);
		var separator = path.LastIndexOf('\\');

		return separator < 0 ? path : path[(separator + 1)..];
	}
}
