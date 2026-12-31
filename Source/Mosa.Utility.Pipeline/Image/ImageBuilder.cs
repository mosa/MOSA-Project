// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Pipeline.Compiler;
using Mosa.Utility.Pipeline.System;

namespace Mosa.Utility.Pipeline.Image;

/// <summary>
/// Stage 3, the Image Builder (pipeline specification §8). The fixed
/// chain is: the input handler, the specification handler (or the
/// stage's default handler when no specification is given), the
/// caller's injection handler when one is supplied (§8.5), and the
/// build handler. The image is written to a stream; the returned
/// container holds the image-manifest (its pairs and commands, as built).
/// </summary>
public sealed class ImageBuilder
{
	public VirtualContainer Build(
		VirtualContainer input,
		ImageBuilderOptions options,
		Stream output,
		ContainerHandler injection = null)
	{
		ArgumentNullException.ThrowIfNull(input);
		ArgumentNullException.ThrowIfNull(output);

		var working = new VirtualContainer();

		new InputHandler(input).Apply(working);

		return Run(working, options, output, injection);
	}

	/// <summary>
	/// Builds from a bare kernel file: the earlier stages' default
	/// handlers compose into the chain (the compiler head's default
	/// handler, then the System Builder's default handler), so the
	/// Image Builder runs from the kernel file end to end.
	/// </summary>
	public VirtualContainer Build(
		string kernelPath,
		ImageBuilderOptions options,
		Stream output,
		ContainerHandler injection = null)
	{
		ArgumentNullException.ThrowIfNull(output);
		options ??= new ImageBuilderOptions();

		var working = new VirtualContainer();

		new KernelFileHandler(kernelPath, options.Platform).Apply(working);
		new DefaultSystemHandler().Apply(working);

		return Run(working, options, output, injection);
	}

	private static VirtualContainer Run(VirtualContainer working, ImageBuilderOptions options, Stream output, ContainerHandler injection)
	{
		options ??= new ImageBuilderOptions();

		// Package inputs must carry their platform; -platform is only a
		// source for a loose kernel file (pipeline specification §8.1).
		if (string.IsNullOrWhiteSpace(working.GetValue("platform")))
			throw new InvalidOperationException("The platform cannot be resolved: the input carries no platform= value (pipeline specification §8.1).");

		ContainerHandler layoutHandler = options.SpecificationFile != null
			? new SpecificationHandler(new SpecificationVirtualPackage(options.SpecificationFile))
			: new DefaultImageHandler();

		switch (layoutHandler)
		{
			case SpecificationHandler specificationHandler:
				specificationHandler.Prepare(working);
				break;

			case DefaultImageHandler:
				break;

			default:
				throw new InvalidOperationException("The layout handler produced no layout.");
		}

		injection?.Apply(working);
		working.MarkReferencedMetadata(working.Commands.OfType<MetadataCommand>());
		working.MarkManifestMetadata();

		var layout = layoutHandler switch
		{
			SpecificationHandler specificationHandler => ResolveLayout(specificationHandler, working),
			DefaultImageHandler defaultHandler => ResolveLayout(defaultHandler, working),
			_ => throw new InvalidOperationException("The layout handler produced no layout.")
		};

		new BuildHandler(layout, output).Apply(working);

		return working;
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
