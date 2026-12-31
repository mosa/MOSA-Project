// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO.Compression;
using System.Text;

namespace Mosa.Utility.Pipeline;

/// <summary>
/// The zip backing of a virtual package. The specification is located by
/// the package root rule (pipeline specification §4.2): at the zip's
/// root, or in the single subfolder when the root holds only that
/// subfolder and no files; otherwise the package is malformed.
/// </summary>
public sealed class ZipVirtualPackage : VirtualPackage, IDisposable
{
	private static readonly string[] KnownSpecifications =
	[
		"system-manifest.txt",
		"kernel-manifest.txt",
		"component-specification.txt",
		"image-manifest.txt"
	];

	private readonly ZipArchive archive;
	private readonly Stream stream;
	private readonly bool ownsStream;
	private readonly string rootPrefix;

	public override string SpecificationName { get; }

	public ZipVirtualPackage(string path)
		: this(File.OpenRead(path ?? throw new ArgumentNullException(nameof(path))), null, ownsStream: true)
	{
	}

	public ZipVirtualPackage(Stream stream, string specificationName = null)
		: this(stream, specificationName, ownsStream: false)
	{
	}

	private ZipVirtualPackage(Stream stream, string specificationName, bool ownsStream)
	{
		ArgumentNullException.ThrowIfNull(stream);

		this.stream = stream;
		this.ownsStream = ownsStream;
		var initialized = false;

		try
		{
			archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);

			if (specificationName != null)
			{
				SpecificationName = specificationName;
				rootPrefix = FindRoot(specificationName)
					?? throw new InvalidOperationException($"The package is malformed: the manifest '{specificationName}' was not found at the package root.");
			}
			else
			{
				foreach (var candidate in KnownSpecifications)
				{
					var root = FindRoot(candidate);

					if (root != null)
					{
						SpecificationName = candidate;
						rootPrefix = root;
						break;
					}
				}

				if (SpecificationName == null)
					throw new InvalidOperationException($"The package is malformed: none of the known specifications ({string.Join(", ", KnownSpecifications)}) was found at the package root.");
			}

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
		const string prefix = "component-specification-";
		const string suffix = ".txt";

		foreach (var entry in archive.Entries)
		{
			if (!entry.FullName.StartsWith(rootPrefix, StringComparison.Ordinal))
				continue;

			var name = entry.FullName[rootPrefix.Length..];

			if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
				&& name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
				&& int.TryParse(name.AsSpan(prefix.Length, name.Length - prefix.Length - suffix.Length), out var number)
				&& number > 0)
				yield return VirtualFile.FromZipEntry(name, archive, entry.FullName);
		}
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
