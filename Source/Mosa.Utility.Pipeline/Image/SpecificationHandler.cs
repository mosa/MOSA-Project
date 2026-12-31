// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Pipeline.Image;

/// <summary>
/// The Image Builder's specification handler: inputs the image and
/// filesystem specification (§8.2) into the container and resolves the
/// layout — relative sizes and defaults to concrete values (T3).
/// </summary>
public sealed class SpecificationHandler : ContainerHandler
{
	private readonly VirtualPackage specification;

	public SpecificationHandler(VirtualPackage specification)
	{
		ArgumentNullException.ThrowIfNull(specification);
		this.specification = specification;
	}

	/// <summary>
	/// The resolved layout; valid after <see cref="Apply"/> has run.
	/// </summary>
	public ImageLayout Layout { get; private set; }

	public override void Apply(VirtualContainer container)
	{
		// The component pairs carried in the system package override the
		// specification (§8 step 1): capture them before the
		// specification's own pairs are added to the container.
		var overrideDiskType = container.GetValue("disktype");
		var overrideDiskSize = container.GetValue("disksize");
		var overrideBootCode = container.GetValue("bootcode");

		var parsed = ImageSpecification.Parse(specification.ReadSpecificationText());

		if (parsed.Partitions.Count > 1)
			throw new NotSupportedException($"The specification names {parsed.Partitions.Count} partitions: the first build builds a single partition (v1).");

		// The specification's platform= is a check, not a source (§8.2):
		// disagreement with the resolved platform fails the build.
		var platform = container.GetValue("platform");
		if (parsed.Platform != null && platform != null && !parsed.Platform.Equals(platform, StringComparison.OrdinalIgnoreCase))
			throw new InvalidOperationException($"The specification's platform '{parsed.Platform}' disagrees with the input's platform '{platform}'.");

		foreach (var pair in parsed.Pairs)
		{
			if (!pair.Key.Equals("platform", StringComparison.OrdinalIgnoreCase))
				container.Add(pair.Key, pair.Value);
		}

		foreach (var command in parsed.Commands)
			container.Add(command);

		Layout = ImageLayoutResolver.Resolve(container, parsed, overrideDiskType, overrideDiskSize, overrideBootCode, out var bootCodeName);
		ImageLayoutResolver.RecordPairs(container, Layout, bootCodeName);
	}
}
