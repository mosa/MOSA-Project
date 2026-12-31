// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Pipeline;

/// <summary>
/// A package under one API, with two backings: a zip file, or a
/// specification file on disk. A stage consumes the package without
/// knowing which backing it was given; the backing decides how the
/// specification's file references resolve.
/// </summary>
public abstract class VirtualPackage
{
	/// <summary>
	/// The file name of the specification this package carries, at its root.
	/// </summary>
	public abstract string SpecificationName { get; }

	/// <summary>
	/// Reads the text of the specification this package carries.
	/// </summary>
	public abstract string ReadSpecificationText();

	/// <summary>
	/// Resolves a file reference from the specification to a virtual file,
	/// or returns null when the package does not contain it.
	/// </summary>
	public abstract VirtualFile ResolveFile(string name);

	/// <summary>
	/// Reads the specification this package carries and returns the
	/// container it describes: its pairs and commands, the specification
	/// file itself, every file the specification references, and any
	/// earlier stage's manifest carried in the package.
	/// </summary>
	public virtual VirtualContainer ReadContainer()
	{
		var container = VirtualContainer.FromManifestText(ReadSpecificationText());

		var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		void AddFile(VirtualFile file)
		{
			if (file != null && added.Add(VirtualContainer.NormalizeName(file.Name)))
				container.Add(file);
		}

		AddFile(ResolveFile(SpecificationName));

		foreach (var command in container.Commands.ToList())
		{
			switch (command)
			{
				case FileCommand fileCommand when !ContainsWildcard(fileCommand.Source):
					AddFile(ResolveRequired(fileCommand.Source));
					break;

				case MetadataCommand metadataCommand:
					AddFile(ResolveRequired(metadataCommand.FileName));
					break;
			}
		}

		foreach (var key in new[] { "kernel", "bootcode" })
		{
			var name = container.GetValue(key);

			if (!string.IsNullOrEmpty(name))
				AddFile(ResolveRequired(name));
		}

		// Earlier stages' manifests travel forward, unchanged (pipeline
		// specification §5.1). The package's own specification is already in.
		foreach (var manifest in new[] { "kernel-manifest.txt", "system-manifest.txt", "image-manifest.txt" })
		{
			if (!string.Equals(manifest, SpecificationName, StringComparison.OrdinalIgnoreCase))
				AddFile(ResolveFile(manifest));
		}

		return container;
	}

	private VirtualFile ResolveRequired(string name)
		=> ResolveFile(name)
			?? throw new InvalidOperationException($"The specification '{SpecificationName}' names the file '{name}', which the package does not contain.");

	internal static bool ContainsWildcard(string name) => name.Contains('*') || name.Contains('?');
}
