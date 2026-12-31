// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Pipeline.Image;

/// <summary>
/// The Image Builder's build handler (last in its chain): resolves the
/// final file layout, generates the image, and records the
/// image-manifest in the container — the build as built (§8.6).
/// </summary>
public sealed class BuildHandler : ContainerHandler
{
	private readonly ImageLayout layout;
	private readonly Stream output;

	public BuildHandler(ImageLayout layout, Stream output)
	{
		ArgumentNullException.ThrowIfNull(layout);
		ArgumentNullException.ThrowIfNull(output);
		this.layout = layout;
		this.output = output;
	}

	public override void Apply(VirtualContainer container)
	{
		if (container.GetFile("image-manifest.txt") != null)
			throw new InvalidOperationException("The metadata file 'image-manifest.txt' conflicts with another package file.");

		var placement = FilePlacement.Resolve(container);
		var partition = layout.Partitions[0];

		// Fail before generating when the final content — which the
		// injection handler may have grown past the resolved layout —
		// cannot fit the partition.
		var lengths = new List<long>();
		var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		foreach (var resolved in placement.Files)
		{
			lengths.Add(ImageSizing.GetLength(resolved.File));
			var directory = resolved.TargetPath;

			while ((directory = DirectoryOf(directory)).Length > 0)
				directories.Add(directory);
		}

		foreach (var folder in placement.Folders)
			directories.Add(folder);

		if (ImageSizing.ContentSectors(lengths, directories.Count, 0) > partition.Size / ImageSizing.SectorSize)
			throw new InvalidOperationException($"The image content ({lengths.Sum()} bytes in {lengths.Count} files) does not fit the partition size of {partition.Size} bytes.");

		ImageGenerator.Generate(layout, placement.Files, placement.Folders, placement.FolderAttributes, output);

		// Record the build as built: the container's commands become the
		// placed layout — the kernel's file command first (§8.1), then
		// the folders and their attributes, then each placed file exactly once.
		container.ClearCommands();
		container.Add(new SelectCommand(partition.Name));

		foreach (var folder in placement.AllFolders)
			container.Add(new MkdirCommand(folder));

		foreach (var folder in placement.AllFolders)
		{
			if (placement.FolderAttributes.TryGetValue(folder, out var folderAttributes))
			{
				foreach (var attribute in new[] { FatAttributes.ReadOnly, FatAttributes.Hidden, FatAttributes.System, FatAttributes.Archive })
				{
					if ((folderAttributes & attribute) == attribute)
						container.Add(new AttribCommand(AttributeName(attribute), folder));
				}
			}
		}

		foreach (var resolved in placement.Files)
		{
			container.Add(new FileCommand(resolved.File.Name,
				VirtualContainer.NamesEqual(resolved.TargetPath, resolved.File.Name) ? null : resolved.TargetPath));

			foreach (var attribute in new[] { FatAttributes.ReadOnly, FatAttributes.Hidden, FatAttributes.System, FatAttributes.Archive })
			{
				if ((resolved.Attributes & attribute) == attribute)
					container.Add(new AttribCommand(AttributeName(attribute), resolved.TargetPath));
			}
		}

		container.Add(VirtualFile.FromBytes("image-manifest.txt", global::System.Text.Encoding.UTF8.GetBytes(container.ToManifestText())).AsMetadata());
	}

	private static string AttributeName(FatAttributes attribute) => attribute switch
	{
		FatAttributes.ReadOnly => "read-only",
		FatAttributes.Hidden => "hidden",
		FatAttributes.System => "system",
		FatAttributes.Archive => "archive",
		_ => throw new ArgumentOutOfRangeException(nameof(attribute), attribute, "Unknown FAT attribute.")
	};

	private static string DirectoryOf(string path)
	{
		var separator = path.LastIndexOf('\\');

		return separator < 0 ? string.Empty : path[..separator];
	}
}
