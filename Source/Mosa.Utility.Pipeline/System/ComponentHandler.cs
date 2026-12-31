// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Pipeline.System;

/// <summary>
/// The System Builder's component handler (last in its chain): for each
/// component package, in order, it reads the package's container and
/// copies it in — the merge of pipeline specification §7 step 3. The
/// component's own specification file is added renamed
/// component-specification-{n}.txt, in processing order (§7).
/// </summary>
public sealed class ComponentHandler : ContainerHandler
{
	private readonly IReadOnlyList<VirtualPackage> components;

	public ComponentHandler(IReadOnlyList<VirtualPackage> components)
	{
		ArgumentNullException.ThrowIfNull(components);
		this.components = components;
	}

	public override void Apply(VirtualContainer container)
	{
		var number = 0;

		foreach (var component in components)
		{
			number++;
			var source = component.ReadContainer();

			foreach (var pair in source.KeyValues)
				container.Add(pair.Key, pair.Value);

			foreach (var command in source.Commands)
				container.Add(command);

			foreach (var file in source.Files)
			{
				if (VirtualContainer.NamesEqual(file.Name, component.SpecificationName))
				{
					var renamed = $"component-specification-{number}.txt";
					container.Add(VirtualFile.FromStream(renamed, () => file.OpenRead()));
				}
				else
				{
					container.Add(file);
				}
			}
		}
	}
}
