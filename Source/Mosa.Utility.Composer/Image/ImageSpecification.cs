// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Composer.Image;

/// <summary>
/// The parsed image specification (Composer specification §8.2):
/// image-level pairs, the numbered partition pairs, and the file
/// layout commands, read top to bottom. Values here are as written —
/// resolution to concrete values is the layout resolver's work.
/// </summary>
internal sealed class ImageSpecification
{
	public string DiskType { get; private set; }

	public string DiskSize { get; private set; }

	public string BootCode { get; private set; }

	public string Platform { get; private set; }

	public List<PartitionSpecification> Partitions { get; private set; } = new();

	public List<Command> Commands { get; } = new();

	public List<NameValueItem> Pairs { get; } = new();

	public static ImageSpecification Parse(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		var specification = new ImageSpecification();

		foreach (var rawLine in text.Split('\n'))
		{
			var line = rawLine.TrimEnd('\r');

			if (SpecificationText.TryParseCommand(line, out var command))
			{
				specification.Commands.Add(command);
				continue;
			}

			if (!SpecificationText.TryParsePair(line, out var pair))
				continue; // blank line or comment

			switch (pair.Name.ToLowerInvariant())
			{
				case "disktype": specification.DiskType = pair.Value; break;
				case "disksize": specification.DiskSize = pair.Value; break;
				case "bootcode": specification.BootCode = pair.Value; break;
				case "platform": specification.Platform = pair.Value; break;
			}

			specification.Pairs.Add(pair);
		}

		specification.Partitions = ReadPartitions(specification.Pairs);

		return specification;
	}

	/// <summary>
	/// Reads the partition settings out of a set of pairs: the flat
	/// partition-{property}-{index} pairs of §8.2 — the number is the
	/// partition's identity. The indices present must start at 0 and be
	/// contiguous, at most 4 partitions (indices 0–3) are supported,
	/// and size=rest is allowed only on the highest index present.
	/// A later pair for the same property of the same partition
	/// replaces an earlier one.
	/// </summary>
	internal static List<PartitionSpecification> ReadPartitions(IEnumerable<NameValueItem> pairs)
	{
		var found = new Dictionary<int, PartitionSpecification>();

		foreach (var pair in pairs)
		{
			var name = pair.Name;

			if (!name.StartsWith("partition-", StringComparison.OrdinalIgnoreCase)
				&& !name.Equals("partition", StringComparison.OrdinalIgnoreCase))
				continue;

			if (!TrySplitPartitionName(name, out var property, out var index))
				throw new FormatException($"The pair name '{name}' is not valid: partition settings are partition-{{property}}-{{index}} pairs (properties: name, size, offset, type, filesystem, label, bootable, image; index 0 to 3), as in 'partition-size-0'.");

			if (index > 3)
				throw new FormatException($"The pair '{name}' names partition {index}: at most 4 partitions are supported (indices 0 to 3).");

			if (!found.TryGetValue(index, out var partition))
			{
				partition = new PartitionSpecification { Index = index };
				found.Add(index, partition);
			}

			if (!partition.TrySet(property, pair.Value))
				throw new FormatException($"The pair name '{name}' is not valid: '{property}' is not a partition property (name, size, offset, type, filesystem, label, bootable, image).");
		}

		if (found.Count == 0)
			return new List<PartitionSpecification>();

		var highest = found.Keys.Max();

		for (var index = 0; index <= highest; index++)
		{
			if (!found.ContainsKey(index))
				throw new FormatException($"The partition indices are not contiguous: partition {index} is not defined, but partition {highest} is. Partition indices start at 0, with no gaps.");
		}

		foreach (var partition in found.Values)
		{
			if (partition.Size != null
				&& partition.Size.Trim().Equals("rest", StringComparison.OrdinalIgnoreCase)
				&& partition.Index != highest)
				throw new FormatException($"partition-size-{partition.Index}=rest is not valid: 'rest' is allowed only on the last partition (partition {highest}).");
		}

		return found.Values.OrderBy(partition => partition.Index).ToList();
	}

	private static bool TrySplitPartitionName(string name, out string property, out int index)
	{
		property = null;
		index = -1;

		if (!name.StartsWith("partition-", StringComparison.OrdinalIgnoreCase))
			return false;

		var body = name["partition-".Length..];
		var dash = body.LastIndexOf('-');

		if (dash <= 0)
			return false;

		property = body[..dash].ToLowerInvariant();

		return int.TryParse(body[(dash + 1)..], out index) && index >= 0;
	}
}

internal sealed class PartitionSpecification
{
	public int Index { get; set; }

	public string Name { get; private set; }

	public string Size { get; private set; }

	public string Offset { get; private set; }

	public string Type { get; private set; }

	public string FileSystem { get; private set; }

	public string Label { get; private set; }

	public string Bootable { get; private set; }

	public string Image { get; private set; }

	public bool TrySet(string property, string value)
	{
		switch (property)
		{
			case "name": Name = value; return true;
			case "size": Size = value; return true;
			case "offset": Offset = value; return true;
			case "type": Type = value; return true;
			case "filesystem": FileSystem = value; return true;
			case "label": Label = value; return true;
			case "bootable": Bootable = value; return true;
			case "image": Image = value; return true;
			default: return false;
		}
	}
}
