// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Pipeline.Image;

/// <summary>
/// The parsed image and filesystem specification (pipeline
/// specification §8.2): image-level pairs, partition blocks, and the
/// file layout commands, read top to bottom. Values here are as
/// written — resolution to concrete values is the layout resolver's work.
/// </summary>
internal sealed class ImageSpecification
{
	public string DiskType { get; private set; }

	public string DiskSize { get; private set; }

	public string BootCode { get; private set; }

	public string Platform { get; private set; }

	public List<PartitionSpecification> Partitions { get; } = new();

	public List<Command> Commands { get; } = new();

	public List<KeyValueItem> Pairs { get; } = new();

	public static ImageSpecification Parse(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		var specification = new ImageSpecification();
		PartitionSpecification current = null;
		var inSettings = false;

		foreach (var rawLine in text.Split('\n'))
		{
			var line = rawLine.TrimEnd('\r');

			if (SpecificationText.TryParseCommand(line, out var command))
			{
				inSettings = false;
				specification.Commands.Add(command);
				continue;
			}

			if (!SpecificationText.TryParsePair(line, out var pair))
				continue; // blank line or comment

			var key = pair.Key.ToLowerInvariant();

			if (key == "partition")
			{
				current = new PartitionSpecification { Name = pair.Value };
				specification.Partitions.Add(current);
				inSettings = true;
				specification.Pairs.Add(pair);
				continue;
			}

			if (current != null && inSettings && current.TrySet(key, pair.Value))
			{
				specification.Pairs.Add(pair);
				continue;
			}

			switch (key)
			{
				case "disktype": specification.DiskType = pair.Value; break;
				case "disksize": specification.DiskSize = pair.Value; break;
				case "bootcode": specification.BootCode = pair.Value; break;
				case "platform": specification.Platform = pair.Value; break;
			}

			specification.Pairs.Add(pair);
		}

		return specification;
	}
}

internal sealed class PartitionSpecification
{
	public string Name { get; set; }

	public string Size { get; private set; }

	public string Offset { get; private set; }

	public string Type { get; private set; }

	public string FileSystem { get; private set; }

	public string Label { get; private set; }

	public string Bootable { get; private set; }

	public string Image { get; private set; }

	public bool TrySet(string key, string value)
	{
		switch (key)
		{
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
