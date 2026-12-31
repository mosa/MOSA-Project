// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;

namespace Mosa.Utility.Pipeline;

/// <summary>
/// The specification-file backing of a virtual package: the package is a
/// specification file on disk, and every file it references is resolved
/// relative to the specification file's folder.
/// </summary>
public sealed class SpecificationVirtualPackage : VirtualPackage
{
	private readonly string specificationPath;
	private readonly string folder;

	public SpecificationVirtualPackage(string specificationPath)
	{
		ArgumentException.ThrowIfNullOrEmpty(specificationPath);

		if (!File.Exists(specificationPath))
			throw new FileNotFoundException($"The specification file '{specificationPath}' does not exist.", specificationPath);

		this.specificationPath = Path.GetFullPath(specificationPath);
		folder = Path.GetDirectoryName(this.specificationPath);
	}

	public override string SpecificationName => Path.GetFileName(specificationPath);

	public override string ReadSpecificationText() => File.ReadAllText(specificationPath, Encoding.UTF8);

	public override VirtualFile ResolveFile(string name)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);

		var path = Path.Combine(folder, name.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar));

		return File.Exists(path) ? VirtualFile.FromFile(name, path) : null;
	}
}
