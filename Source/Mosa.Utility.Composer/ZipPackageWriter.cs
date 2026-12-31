// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Compression;

namespace Mosa.Utility.Composer;

/// <summary>
/// Writes a container as a zip package (Composer specification §4.1/§4.4):
/// one entry per file, entry names with '/' as the separator. A stage's
/// manifest reaches the package as a file the caller adds to the
/// container before writing.
/// </summary>
public static class ZipPackageWriter
{
	public static void Write(VirtualContainer container, Stream stream)
	{
		ArgumentNullException.ThrowIfNull(container);
		ArgumentNullException.ThrowIfNull(stream);

		using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);

		var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		foreach (var file in container.Files)
		{
			var entryName = file.Name.Replace('\\', '/');

			if (!written.Add(entryName))
				continue;

			var entry = archive.CreateEntry(entryName);

			using var source = file.OpenRead();
			using var target = entry.Open();

			source.CopyTo(target);
		}
	}
}
