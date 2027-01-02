// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Composer.Image;

/// <summary>
/// Stage 3, the Image Builder (Composer specification §8). The caller
/// owns the one container and has imported the input into it; the stage
/// manipulates that container in place. The fixed chain is: the
/// specification handler (or the stage's default handler when no
/// specification is given), the caller's injection handler when one is
/// supplied (§8.5), layout resolution over the final container, and
/// the build handler. The image is written to a stream. The platform
/// comes from the container's platform= pair — a package carries it;
/// for a loose kernel file, the caller composes the earlier stages'
/// handlers first (the compiler head's kernel handler, then the
/// System Builder's default handler), as the tool does.
/// </summary>
public sealed class ImageBuilder
{
	public void Build(
		VirtualContainer container,
		VirtualPackage specification,
		Stream output,
		ContainerHandler injection = null)
	{
		ArgumentNullException.ThrowIfNull(container);
		ArgumentNullException.ThrowIfNull(output);

		// The minimum dependency set (§8.1) is resolved here, at the
		// stage that needs it: the kernel and the platform. A
		// command-line platform is only a source for a loose kernel
		// file, never for a package — and a loose kernel's platform
		// was placed in the container by the caller, at the head.
		if (string.IsNullOrWhiteSpace(container.GetValue("kernel")))
			throw new InvalidOperationException("The kernel cannot be resolved: the input carries no kernel= value (Composer specification §8.1).");

		if (string.IsNullOrWhiteSpace(container.GetValue("platform")))
			throw new InvalidOperationException("The platform cannot be resolved: the input carries no platform= value (Composer specification §8.1).");

		var kernelMetadata = container.NameValues.Where(pair => pair.Name.Equals("generation", StringComparison.OrdinalIgnoreCase)
			|| pair.Name.Equals("buildid", StringComparison.OrdinalIgnoreCase)).ToArray();

		ContainerHandler layoutHandler = specification != null
			? new SpecificationHandler(specification)
			: new DefaultImageHandler();

		switch (layoutHandler)
		{
			case SpecificationHandler specificationHandler:
				specificationHandler.Prepare(container);
				break;

			case DefaultImageHandler defaultHandler:
				defaultHandler.Prepare(container);
				break;

			default:
				throw new InvalidOperationException("The layout handler produced no layout.");
		}

		injection?.Apply(container);
		container.RemoveNameValue("generation");
		container.RemoveNameValue("buildid");

		foreach (var pair in kernelMetadata)
			container.Add(pair.Name, pair.Value, pair.Comment);

		container.MarkReferencedMetadata(container.Commands.OfType<MetadataCommand>());
		container.MarkManifestMetadata();

		var layout = layoutHandler switch
		{
			SpecificationHandler specificationHandler => ResolveLayout(specificationHandler, container),
			DefaultImageHandler defaultHandler => ResolveLayout(defaultHandler, container),
			_ => throw new InvalidOperationException("The layout handler produced no layout.")
		};

		new BuildHandler(layout, output).Apply(container);
	}

	private static ImageLayout ResolveLayout(SpecificationHandler handler, VirtualContainer container)
	{
		handler.ResolveLayout(container);

		return handler.Layout;
	}

	private static ImageLayout ResolveLayout(DefaultImageHandler handler, VirtualContainer container)
	{
		handler.ResolveLayout(container);

		return handler.Layout;
	}
}
