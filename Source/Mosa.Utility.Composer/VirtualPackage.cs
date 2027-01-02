// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Composer;

/// <summary>
/// A package under one API, with two backings: a zip file, or a
/// specification file on disk. A stage consumes the package without
/// knowing which backing it was given; the backing decides how the
/// specification's file references resolve.
/// </summary>
public abstract class VirtualPackage
{
	public const string PackageSpecificationName = "package-specification.txt";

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
	/// earlier package specifications carried in the package.
	/// </summary>
	public virtual VirtualContainer ReadContainer()
	{
		var container = VirtualContainer.FromManifestText(ReadSpecificationText());

		var added = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

		void AddFile(VirtualFile file, bool metadata = false)
		{
			if (file == null)
				return;

			var name = VirtualContainer.NormalizeName(file.Name);

			if (added.TryGetValue(name, out var existingMetadata))
			{
				if (existingMetadata != metadata)
					throw new InvalidOperationException($"The file '{file.Name}' is named as both metadata and image content.");

				return;
			}

			added.Add(name, metadata);
			container.Add(metadata ? file.AsMetadata() : file);
		}

		void AddManifestMetadata(VirtualFile manifest)
		{
			using var stream = manifest.OpenRead();
			using var reader = new StreamReader(stream);
			var content = VirtualContainer.FromManifestText(reader.ReadToEnd());

			foreach (var command in content.Commands.OfType<MetadataCommand>())
				AddFile(ResolveRequired(command.FileName), metadata: true);
		}

		AddFile(ResolveFile(SpecificationName), metadata: true);

		foreach (var command in container.Commands.ToList())
		{
			switch (command)
			{
				case FileCommand fileCommand when !ContainsWildcard(fileCommand.Source):
					AddFile(ResolveRequired(fileCommand.Source));
					break;

				case MetadataCommand metadataCommand:
					AddFile(ResolveRequired(metadataCommand.FileName), metadata: true);
					break;
			}
		}

		foreach (var key in new[] { "kernel", "bootcode" })
		{
			var name = container.GetValue(key);

			if (!string.IsNullOrEmpty(name))
				AddFile(ResolveRequired(name));
		}

		// Earlier package specifications travel forward unchanged. Their
		// metadata references remain records even after the current stage
		// has replaced the package's own specification.
		foreach (var file in AdditionalMetadataFiles())
			AddFile(file, metadata: true);

		foreach (var specification in container.Files.Where(file =>
			VirtualContainer.IsPackageSpecificationName(file.Name)
			|| VirtualContainer.NamesEqual(file.Name, SpecificationName)).ToList())
			AddManifestMetadata(specification);

		return container;
	}

	protected virtual IEnumerable<VirtualFile> AdditionalMetadataFiles() => [];

	private VirtualFile ResolveRequired(string name)
		=> ResolveFile(name)
			?? throw new InvalidOperationException($"The specification '{SpecificationName}' names the file '{name}', which the package does not contain.");

	internal static bool ContainsWildcard(string name) => name.Contains('*') || name.Contains('?');
}
