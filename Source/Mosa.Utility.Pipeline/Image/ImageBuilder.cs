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

		// Platform resolution (§8.1): the input's platform is the one
		// used — a platform given in the options is ignored when the
		// input carries one; with no source at all, the build fails.
		if (working.GetValue("platform") == null)
		{
			if (options.Platform == null)
				throw new InvalidOperationException("The platform cannot be resolved: the input carries no platform= pair and -platform was not given (pipeline specification §8.1).");

			working.Add("platform", options.Platform);
		}

		ContainerHandler layoutHandler = options.SpecificationFile != null
			? new SpecificationHandler(new SpecificationVirtualPackage(options.SpecificationFile))
			: new DefaultImageHandler();

		layoutHandler.Apply(working);

		var layout = layoutHandler switch
		{
			SpecificationHandler specificationHandler => specificationHandler.Layout,
			DefaultImageHandler defaultHandler => defaultHandler.Layout,
			_ => throw new InvalidOperationException("The layout handler produced no layout.")
		};

		injection?.Apply(working);

		new BuildHandler(layout, output).Apply(working);

		return working;
	}
}
