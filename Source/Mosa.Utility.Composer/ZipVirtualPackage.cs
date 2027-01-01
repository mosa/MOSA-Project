// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Compression;
using System.Text;

namespace Mosa.Utility.Composer;

/// <summary>
/// The zip backing of a virtual package. The specification is located by
/// the package root rule (Composer specification §4.2): at the zip's
/// root, or in the single subfolder when the root holds only that
/// subfolder and no files; otherwise the package is malformed.
/// </summary>
public sealed class ZipVirtualPackage : VirtualPackage, IDisposable
{
	private readonly ZipArchive archive;
	private readonly Stream stream;
	private readonly bool ownsStream;
	private readonly string rootPrefix;

	public override string SpecificationName { get; }

	public ZipVirtualPackage(string path)
		: this(File.OpenRead(path ?? throw new ArgumentNullException(nameof(path))), ownsStream: true)
	{
	}

	public ZipVirtualPackage(Stream stream)
		: this(stream, ownsStream: false)
	{
	}

	private ZipVirtualPackage(Stream stream, bool ownsStream)
	{
		ArgumentNullException.ThrowIfNull(stream);

		this.stream = stream;
		this.ownsStream = ownsStream;
		var initialized = false;

		try
		{
			archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);

			SpecificationName = VirtualPackage.PackageSpecificationName;
			rootPrefix = FindRoot(SpecificationName)
				?? throw new InvalidOperationException($"The package is malformed: the specification '{SpecificationName}' was not found at the package root.");

			initialized = true;
		}
		finally
		{
			if (!initialized)
			{
				try
				{
					archive?.Dispose();
				}
				finally
				{
					if (ownsStream)
						stream.Dispose();
				}
			}
		}
	}

	public override string ReadSpecificationText()
	{
		var entry = archive.GetEntry(rootPrefix + SpecificationName)
			?? throw new InvalidOperationException($"The package does not contain its specification '{SpecificationName}'.");

		using var reader = new StreamReader(entry.Open(), Encoding.UTF8);

		return reader.ReadToEnd();
	}

	public override VirtualFile ResolveFile(string name)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);

		var entryName = rootPrefix + name.Replace('\\', '/');
		var entry = FindEntry(entryName);

		return entry == null ? null : VirtualFile.FromZipEntry(name, archive, entry.FullName);
	}

	protected override IEnumerable<VirtualFile> AdditionalMetadataFiles()
	{
		var specifications = new List<(int Number, ZipArchiveEntry Entry)>();

		foreach (var entry in archive.Entries)
		{
			if (!entry.FullName.StartsWith(rootPrefix, StringComparison.Ordinal))
				continue;

			var name = entry.FullName[rootPrefix.Length..];

			if (VirtualContainer.TryGetCarriedSpecificationNumber(name, out var number))
				specifications.Add((number, entry));
		}

		foreach (var (_, entry) in specifications.OrderBy(specification => specification.Number))
			yield return VirtualFile.FromZipEntry(entry.FullName[rootPrefix.Length..], archive, entry.FullName);
	}

	public void Dispose()
	{
		archive.Dispose();

		if (ownsStream)
			stream.Dispose();
	}

	/// <summary>
	/// Applies the package root rule for one specification name: returns the
	/// entry-name prefix of the package root ("" or "folder/"), or null when
	/// the specification is not at a package root.
	/// </summary>
	private string FindRoot(string specificationName)
	{
		if (archive.GetEntry(specificationName) != null)
			return string.Empty;

		var rootFiles = false;
		var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		foreach (var entry in archive.Entries)
		{
			var slash = entry.FullName.IndexOf('/');

			if (slash < 0)
				rootFiles = true;
			else
				folders.Add(entry.FullName[..slash]);
		}

		if (rootFiles || folders.Count != 1)
			return null;

		var prefix = folders.Single() + "/";

		return archive.GetEntry(prefix + specificationName) != null ? prefix : null;
	}

	private ZipArchiveEntry FindEntry(string entryName)
	{
		foreach (var entry in archive.Entries)
		{
			if (string.Equals(entry.FullName, entryName, StringComparison.OrdinalIgnoreCase))
				return entry;
		}

		return null;
	}
}
