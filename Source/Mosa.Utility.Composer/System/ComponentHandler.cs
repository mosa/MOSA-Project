// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Composer.System;

/// <summary>
/// The System Builder's component handler (last in its chain): for each
/// component package, in order, it reads the package's container and
/// copies it in — the merge of Composer specification §7 step 3. The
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
			var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

			foreach (var file in source.Files)
			{
				if (VirtualContainer.NamesEqual(file.Name, component.SpecificationName))
				{
					var renamed = $"component-specification-{number}.txt";

					if (container.GetFile(renamed) != null)
						throw new InvalidOperationException($"The metadata file '{renamed}' conflicts with another package file.");

					container.Add(VirtualFile.FromStream(renamed, file.OpenRead).AsMetadata());
					continue;
				}

				var normalized = VirtualContainer.NormalizeName(file.Name);
				var candidate = file.Name;
				var suffix = 0;

				while (container.GetFile(candidate) != null)
					candidate = $"components\\{number}-{++suffix}\\{normalized}";

				names[normalized] = candidate;
				container.Add(candidate == file.Name ? file : VirtualFile.FromStream(candidate, file.OpenRead));
			}

			foreach (var pair in source.NameValues)
			{
				var value = pair.Value;

				if (string.Equals(pair.Name, "bootcode", StringComparison.OrdinalIgnoreCase)
					&& names.TryGetValue(VirtualContainer.NormalizeName(value), out var renamed))
					value = renamed;

				container.Add(pair.Name, value, pair.Comment);
			}

			foreach (var command in source.Commands)
			{
				if (command is FileCommand file
					&& names.TryGetValue(VirtualContainer.NormalizeName(file.Source), out var renamed)
					&& !VirtualContainer.NamesEqual(file.Source, renamed))
					container.Add(new FileCommand(renamed, file.Target ?? file.Source, file.Partition) with { Comment = file.Comment });
				else
					container.Add(command);
			}
		}
	}
}
