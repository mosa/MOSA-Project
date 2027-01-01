// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Composer.Image;

/// <summary>
/// The Image Builder's specification handler: places the image
/// specification (§8.2) into the container — its pairs and commands,
/// as written — and, after any injection handler has run, resolves
/// the layout from the final container. The specification file itself
/// is captured into the container as a metadata file, under the name
/// it was given. The pairs a component carried in (§8.4) override the
/// specification's: they are captured before the specification is
/// placed and restored after it.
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

	private ImageSpecification parsed;
	private string componentDiskType;
	private string componentDiskSize;
	private string componentBootCode;

	public override void Apply(VirtualContainer container)
	{
		Prepare(container);
		ResolveLayout(container);
	}

	internal void Prepare(VirtualContainer container)
	{
		// The component pairs carried in the system package override the
		// specification (§8 step 1): capture them before the
		// specification's own pairs are added to the container.
		componentDiskType = container.GetValue("disktype");
		componentDiskSize = container.GetValue("disksize");
		componentBootCode = container.GetValue("bootcode");

		var specificationFile = specification.ResolveFile(specification.SpecificationName)
			?? throw new InvalidOperationException($"The image specification '{specification.SpecificationName}' could not be resolved.");

		using var specificationStream = specificationFile.OpenRead();
		using var copy = new MemoryStream();
		specificationStream.CopyTo(copy);
		var specificationBytes = copy.ToArray();

		using var reader = new StreamReader(new MemoryStream(specificationBytes, writable: false));
		parsed = ImageSpecification.Parse(reader.ReadToEnd());

		if (container.GetFile(specification.SpecificationName) != null)
			throw new InvalidOperationException($"The metadata file '{specification.SpecificationName}' conflicts with another package file.");

		container.Add(VirtualFile.FromBytes(specification.SpecificationName, specificationBytes).AsMetadata());

		// The specification's platform= is a check, not a source (§8.2):
		// disagreement with the resolved platform fails the build.
		var platform = container.GetValue("platform");

		if (parsed.Platform != null && platform != null && !parsed.Platform.Equals(platform, StringComparison.OrdinalIgnoreCase))
			throw new InvalidOperationException($"The specification's platform '{parsed.Platform}' disagrees with the input's platform '{platform}'.");

		foreach (var pair in parsed.Pairs)
		{
			if (!pair.Name.Equals("platform", StringComparison.OrdinalIgnoreCase))
				container.Add(pair.Name, pair.Value, pair.Comment);
		}

		foreach (var command in parsed.Commands)
			container.Add(command);

		// Restore component-level values after importing specification pairs.
		// Injection then runs last and can override these effective values.
		if (componentDiskType != null)
			container.Add("disktype", componentDiskType);
		if (componentDiskSize != null)
			container.Add("disksize", componentDiskSize);
		if (componentBootCode != null)
			container.Add("bootcode", componentBootCode);
	}

	internal void ResolveLayout(VirtualContainer container)
	{
		Layout = ImageLayoutResolver.Resolve(container, out var bootCodeName);

		ImageLayoutResolver.RecordPairs(container, Layout, bootCodeName);
	}
}
