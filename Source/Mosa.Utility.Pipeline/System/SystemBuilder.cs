// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Pipeline.System;

/// <summary>
/// Stage 2, the System Builder (pipeline specification §7). The fixed
/// chain is: the input handler (when a previous stage's container is
/// given), the stage's default handler, and the component handler
/// (when component packages are given).
/// </summary>
public sealed class SystemBuilder
{
	public VirtualContainer Build(
		VirtualContainer input = null,
		IReadOnlyList<VirtualPackage> components = null,
		SystemBuilderOptions options = null)
	{
		var working = new VirtualContainer();
		var chain = new List<ContainerHandler>();

		if (input != null)
			chain.Add(new InputHandler(input));

		chain.Add(new DefaultSystemHandler());

		if (components != null && components.Count > 0)
			chain.Add(new ComponentHandler(components));

		HandlerChain.RunChain(working, chain.ToArray());

		// -platform is recorded when given and the input did not already
		// carry a platform (pipeline specification §7.2: it is used only
		// with a loose kernel file, and ignored with a kernel package).
		if (options?.Platform != null && working.GetValue("platform") == null)
			working.Add("platform", options.Platform);

		return working;
	}
}
