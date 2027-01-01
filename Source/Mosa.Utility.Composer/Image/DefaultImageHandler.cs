// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Composer.Image;

/// <summary>
/// The Image Builder's own default handler: supplies the default
/// specification (Composer specification §8) when no specification is
/// provided — one bootable FAT32 partition named boot, the contents
/// plus 5 MiB of headroom, label mosa — as numbered pairs placed in
/// the container, and, after any injection handler has run, resolves
/// the layout from the final container. A default is placed only
/// where the container carries no pair of that name: carried pairs
/// (and the injection, later) still override.
/// </summary>
public sealed class DefaultImageHandler : ContainerHandler
{
	/// <summary>
	/// The resolved layout; valid after <see cref="Apply"/> has run.
	/// </summary>
	public ImageLayout Layout { get; private set; }

	public override void Apply(VirtualContainer container)
	{
		Prepare(container);
		ResolveLayout(container);
	}

	internal void Prepare(VirtualContainer container)
	{
		AddIfAbsent(container, "partition-name-0", "boot");
		AddIfAbsent(container, "partition-size-0", "+5M");
		AddIfAbsent(container, "partition-filesystem-0", "fat32");
		AddIfAbsent(container, "partition-label-0", "mosa");
		AddIfAbsent(container, "partition-bootable-0", "true");
	}

	internal void ResolveLayout(VirtualContainer container)
	{
		Layout = ImageLayoutResolver.Resolve(container, out var bootCodeName);

		ImageLayoutResolver.RecordPairs(container, Layout, bootCodeName);
	}

	private static void AddIfAbsent(VirtualContainer container, string name, string value)
	{
		if (container.GetValue(name) == null)
			container.Add(name, value);
	}
}
