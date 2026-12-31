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
		var hasKernelManifest = input?.GetFile("kernel-manifest.txt") != null;

		if (hasKernelManifest && string.IsNullOrWhiteSpace(input.GetValue("platform")))
			throw new InvalidOperationException("The kernel manifest must specify a platform.");

		if (input != null)
		{
			foreach (var pair in input.KeyValues)
			{
				if (string.Equals(pair.Key, "kernel", StringComparison.OrdinalIgnoreCase)
					|| string.Equals(pair.Key, "platform", StringComparison.OrdinalIgnoreCase))
					working.Add(pair.Key, pair.Value);
			}

			foreach (var command in input.Commands)
			{
				if (command is FileCommand)
					working.Add(command);
			}

			foreach (var file in input.Files)
				working.Add(file);

			working.MarkReferencedMetadata(input.Commands.OfType<MetadataCommand>());
			working.MarkManifestMetadata();
		}

		new DefaultSystemHandler().Apply(working);

		if (components != null && components.Count > 0)
			new ComponentHandler(components).Apply(working);

		// -platform is used only for a loose kernel, never a kernel package.
		if (!hasKernelManifest && options?.Platform != null && working.GetValue("platform") == null)
			working.Add("platform", options.Platform);

		if (working.GetFile("system-manifest.txt") != null)
			throw new InvalidOperationException("The metadata file 'system-manifest.txt' conflicts with another package file.");

		working.Add(VirtualFile.FromBytes("system-manifest.txt", global::System.Text.Encoding.UTF8.GetBytes(working.ToManifestText())).AsMetadata());

		return working;
	}
}
