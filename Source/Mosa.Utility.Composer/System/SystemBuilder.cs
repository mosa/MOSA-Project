// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Composer.System;

/// <summary>
/// Stage 2, the System Builder (Composer specification §7). The caller
/// owns the one container and has imported the input into it; the stage
/// manipulates that container in place. Its work: take the stage's view
/// of the input (the kernel, platform, generation and build ID pairs,
/// file commands, and files; other kernel manifest pairs and commands
/// belong to Stage 1's record, not the system specification),
/// then run the fixed chain: the stage's default handler, then the
/// component handler (when component packages are given). The system
/// package specification is created from the container when the artifact is
/// persisted — the tool calls CreateManifest (Composer specification §5.1).
/// </summary>
public sealed class SystemBuilder
{
	public void Build(
		VirtualContainer container,
		IReadOnlyList<VirtualPackage> components = null)
	{
		ArgumentNullException.ThrowIfNull(container);

		var hasKernelSpecification = container.GetFile(VirtualPackage.PackageSpecificationName) != null;

		if (hasKernelSpecification && string.IsNullOrWhiteSpace(container.GetValue("platform")))
			throw new InvalidOperationException("The kernel package specification must specify a platform.");

		container.CarryPackageSpecificationForward();

		// The metadata commands have done their naming work once the
		// files they name are marked; the pruning below removes the
		// commands themselves, so mark first.
		container.MarkReferencedMetadata(container.Commands.OfType<MetadataCommand>());
		container.MarkManifestMetadata();

		PruneToTheStagesView(container);

		new DefaultSystemHandler().Apply(container);

		if (components != null && components.Count > 0)
			new ComponentHandler(components).Apply(container);
	}

	/// <summary>
	/// Reduces the container to the System Builder's view of its input:
	/// kernel=, platform=, generation= and buildid= carry in; of the
	/// commands, only the file commands. The files all stay — the
	/// metadata among them now flagged, as marked above.
	/// </summary>
	private static void PruneToTheStagesView(VirtualContainer container)
	{
		foreach (var pair in container.NameValues.ToList())
		{
			if (!string.Equals(pair.Name, "kernel", StringComparison.OrdinalIgnoreCase)
				&& !string.Equals(pair.Name, "platform", StringComparison.OrdinalIgnoreCase)
				&& !string.Equals(pair.Name, "generation", StringComparison.OrdinalIgnoreCase)
				&& !string.Equals(pair.Name, "buildid", StringComparison.OrdinalIgnoreCase))
				container.RemoveNameValue(pair.Name);
		}

		var fileCommands = container.Commands.OfType<FileCommand>().ToList();

		container.ClearCommands();

		foreach (var command in fileCommands)
			container.Add(command);
	}
}
