// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Pipeline.Image;

/// <summary>
/// The Image Builder's own default handler: supplies the default
/// layout (pipeline specification §8) when no specification is
/// provided — one bootable FAT32 partition with the contents plus
/// 5 MiB of headroom, label mosa, GPT unless the platform is x86.
/// The pairs carried in the system package still override (§8 step 1).
/// </summary>
public sealed class DefaultImageHandler : ContainerHandler
{
	/// <summary>
	/// The resolved layout; valid after <see cref="Apply"/> has run.
	/// </summary>
	public ImageLayout Layout { get; private set; }

	public override void Apply(VirtualContainer container) => ResolveLayout(container);

	internal void ResolveLayout(VirtualContainer container)
	{
		Layout = ImageLayoutResolver.Resolve(
			container,
			specification: null,
			container.GetValue("disktype"),
			container.GetValue("disksize"),
			container.GetValue("bootcode"),
			out var bootCodeName);

		ImageLayoutResolver.RecordPairs(container, Layout, bootCodeName);
	}
}
