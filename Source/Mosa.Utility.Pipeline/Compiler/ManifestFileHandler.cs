// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Pipeline.Compiler;

/// <summary>
/// The head of the pipeline's other default handler: imports a manifest
/// file's items — its pairs and its commands — into the container. A
/// manifest is also an input: the manifest one stage emits is imported
/// into the next stage's container.
/// </summary>
public sealed class ManifestFileHandler : ContainerHandler
{
	private readonly string manifestPath;
	private readonly TextReader reader;

	public ManifestFileHandler(string manifestPath)
	{
		ArgumentException.ThrowIfNullOrEmpty(manifestPath);

		if (!File.Exists(manifestPath))
			throw new FileNotFoundException($"The manifest file '{manifestPath}' does not exist.", manifestPath);

		this.manifestPath = manifestPath;
	}

	public ManifestFileHandler(TextReader reader)
	{
		ArgumentNullException.ThrowIfNull(reader);

		this.reader = reader;
	}

	public override void Apply(VirtualContainer container)
	{
		var text = manifestPath != null ? File.ReadAllText(manifestPath) : reader.ReadToEnd();
		var imported = VirtualContainer.FromManifestText(text);

		container.CopyFrom(imported);
	}
}
