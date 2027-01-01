// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Compression;

namespace Mosa.Utility.Composer;

/// <summary>
/// A file in a container: a name plus a content source. The content is
/// materialized only when a consumer opens it through <see cref="OpenRead"/>.
/// A file may carry a comment — the description its naming line gave it,
/// as a manifest's file and metadata lines do (Composer specification §6.1).
/// </summary>
public sealed class VirtualFile
{
	private readonly Func<Stream> openRead;

	private VirtualFile(string name, Func<Stream> openRead, long? length, bool isMetadata = false, string comment = null)
	{
		Name = name;
		this.openRead = openRead;
		Length = length;
		IsMetadata = isMetadata;
		Comment = comment;
	}

	public string Name { get; }

	public bool IsMetadata { get; }

	/// <summary>
	/// The file's comment, or null when it has none.
	/// </summary>
	public string Comment { get; }

	public VirtualFile AsMetadata() => IsMetadata ? this : new VirtualFile(Name, openRead, Length, true, Comment);

	/// <summary>
	/// The content length in bytes, or null when the source cannot say.
	/// </summary>
	public long? Length { get; }

	public Stream OpenRead()
		=> openRead() ?? throw new InvalidOperationException($"The content source of '{Name}' returned no stream.");

	public static VirtualFile FromBytes(string name, byte[] content, string comment = null)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);
		ArgumentNullException.ThrowIfNull(content);

		return new VirtualFile(name, () => new MemoryStream(content, writable: false), content.Length, comment: comment);
	}

	public static VirtualFile FromFile(string name, string path, string comment = null)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);
		ArgumentException.ThrowIfNullOrEmpty(path);

		var info = new FileInfo(path);

		if (!info.Exists)
			throw new FileNotFoundException($"The file '{path}' does not exist.", path);

		return new VirtualFile(name, () => File.OpenRead(path), info.Length, comment: comment);
	}

	public static VirtualFile FromStream(string name, Func<Stream> openRead, string comment = null)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);
		ArgumentNullException.ThrowIfNull(openRead);

		return new VirtualFile(name, openRead, null, comment: comment);
	}

	public static VirtualFile FromZipEntry(string name, ZipArchive archive, string entryName, string comment = null)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);
		ArgumentNullException.ThrowIfNull(archive);
		ArgumentException.ThrowIfNullOrEmpty(entryName);

		var entry = archive.GetEntry(entryName)
			?? throw new InvalidOperationException($"The zip archive does not contain an entry named '{entryName}'.");

		return new VirtualFile(name, () => entry.Open(), entry.Length, comment: comment);
	}
}
