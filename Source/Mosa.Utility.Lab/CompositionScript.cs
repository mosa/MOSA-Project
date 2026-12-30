// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

public enum BootKind
{
	Mbr,
	Gpt,
	None,
}

public enum SizeKind
{
	Fixed,
	Auto,
	Rest,
}

// A size in a build script (spec 13.3): a fixed amount, auto
// (fits the content; Bytes is then any headroom on top - a
// bare "auto" is headroom zero), or rest (partitions only:
// whatever an explicitly sized image leaves).
public readonly record struct SizeSpec(SizeKind Kind, long Bytes)
{
	public static SizeSpec Parse(string text, string context)
	{
		if (text == "auto")
			return new SizeSpec(SizeKind.Auto, 0);

		if (text == "rest")
			return new SizeSpec(SizeKind.Rest, 0);

		if (text.StartsWith("+"))
			return new SizeSpec(SizeKind.Auto, ParseAmount(text[1..], context));

		return new SizeSpec(SizeKind.Fixed, ParseAmount(text, context));
	}

	public static long ParseAmount(string text, string context)
	{
		var multiplier = 1L;
		var digits = text;

		foreach (var (suffix, factor) in new[] { ("GB", 1024L * 1024 * 1024), ("MB", 1024L * 1024), ("KB", 1024L), ("G", 1024L * 1024 * 1024), ("M", 1024L * 1024), ("K", 1024L), ("B", 1L) })
		{
			if (text.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
			{
				multiplier = factor;
				digits = text[..^suffix.Length];
				break;
			}
		}

		if (!long.TryParse(digits, out var value) || value < 0)
			throw new LabException("bad-image", $"{context}: '{text}' is not a size (a number, optionally suffixed K/M/G/KB/MB/GB).");

		return value * multiplier;
	}
}

public abstract record LayoutCommand;

public sealed record FileCommand(string Destination, string SourcePath) : LayoutCommand;

public sealed record MkdirCommand(string Destination) : LayoutCommand;

public sealed record AttributeCommand(string Attribute, string Destination) : LayoutCommand;

public sealed class PartitionSpec
{
	public string Name;
	public SizeSpec? Size;
	public long? Offset;
	public string Type;
	public string FileSystem = "fat32";
	public string Label = "MOSA";
	public bool Bootable;
	public string FillImage;
	public List<LayoutCommand> Commands = new();
}

// A parsed build script (spec 13.3): the image specification
// plus, per partition, the layout commands that compose its
// file system. Packages (the kernel package, the system
// package - one spec for both) are fragments of the same
// grammar, inlined by the parser where a "package" line names
// them. The parser knows nothing of devices or labs; errors
// name their line.
public sealed class CompositionScript
{
	public string Name;
	public string Arch;
	public string Profile = "Default";
	public string Build = "";
	public string Home;
	public BootKind Boot = BootKind.Mbr;
	public bool BootSet;
	public SizeSpec? ImageSize;
	public string BootSectorFile;
	public List<PartitionSpec> Partitions = new();

	public string Identity => Name + "-" + Arch + "-" + Profile;

	public static CompositionScript Parse(string path)
	{
		var full = Path.GetFullPath(path);

		if (!File.Exists(full))
			throw new LabException("bad-image", $"Build script not found: {path}");

		var script = new CompositionScript { Home = Path.GetDirectoryName(full) };
		ParseLines(script, File.ReadAllLines(full), script.Home, Path.GetFileName(full), fragment: false);
		script.Finish();
		return script;
	}

	// A cheap content probe for filing: does this text file
	// look like a build script at all?
	public static bool LooksLikeScript(string path)
	{
		try
		{
			foreach (var raw in File.ReadLines(path).Take(40))
			{
				var line = raw.Trim();

				if (line.StartsWith("set boot") || line.StartsWith("partition ") || line.StartsWith("name ") || line.StartsWith("name="))
					return true;
			}
		}
		catch (IOException)
		{
			return false;
		}
		catch (UnauthorizedAccessException)
		{
			return false;
		}

		return false;
	}

	private void Finish()
	{
		if (Name == null)
			throw new LabException("bad-image", "Build script has no 'name' line - every script names its image.");

		if (Arch == null)
			throw new LabException("bad-image", "Build script has no 'arch' line - every script names its architecture.");

		if (Partitions.Count == 0)
			throw new LabException("bad-image", "Build script declares no partitions and no file commands - there is nothing to compose.");

		if (!BootSet)
			Boot = Partitions.Count == 1 && Partitions[0].Name == "" ? BootKind.None : BootKind.Mbr;

		var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		foreach (var partition in Partitions)
		{
			if (partition.Name != "" && !seen.Add(partition.Name))
				throw new LabException("bad-image", $"Build script declares partition '{partition.Name}' twice.");

			if ((partition.FileSystem is "swap" or "none") && partition.Commands.Count > 0 && partition.FillImage == null)
				throw new LabException("bad-image", $"Partition '{partition.Name}' is filesystem {partition.FileSystem} - it holds no files, so it cannot carry file commands.");

			if (partition.FillImage != null && partition.Commands.Count > 0)
				throw new LabException("bad-image", $"Partition '{partition.Name}' is filled from an image (image=) and also carries file commands - the two are alternatives.");
		}
	}

	private static void ParseLines(CompositionScript script, string[] lines, string home, string sourceName, bool fragment)
	{
		PartitionSpec current = null;

		for (var i = 0; i < lines.Length; i++)
		{
			var lineNumber = i + 1;
			var line = lines[i].Trim();

			if (line.Length == 0 || line.StartsWith("#"))
				continue;

			var context = $"{sourceName} line {lineNumber}";
			var tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			var verb = tokens[0];

			LabException Error(string message) => new("bad-image", $"{context}: {message}");

			(string Key, string Value) Pair(string token)
			{
				var at = token.IndexOf('=');
				return at < 0 ? (token, null) : (token[..at], token[(at + 1)..]);
			}

			string Setting(string[] rest, string what)
			{
				if (rest.Length == 1)
				{
					var (_, value) = Pair(rest[0]);
					return value ?? rest[0];
				}

				if (rest.Length == 2 && rest[1].StartsWith("="))
					return rest[1][1..];

				if (rest.Length >= 2)
					return rest[1];

				throw Error($"'{what}' needs a value.");
			}

			switch (verb)
			{
				case "name":
				case "arch":
				case "profile":
				case "build":
					{
						if (fragment)
							break;

						var value = Setting(tokens[1..], verb);

						switch (verb)
						{
							case "name": script.Name = value; break;
							case "arch": script.Arch = value; break;
							case "profile": script.Profile = value; break;
							default: script.Build = value; break;
						}

						break;
					}
				case "size" when current == null:
					{
						if (fragment)
							throw Error("a package fragment cannot set the image size.");

						script.ImageSize = SizeSpec.Parse(Setting(tokens[1..], "size"), context);
						break;
					}
				case "set":
					{
						if (fragment)
							throw Error("a package fragment cannot set the boot table.");

						if (tokens.Length < 3 || tokens[1] != "boot")
							throw Error("expected 'set boot mbr', 'set boot gpt', or 'set boot none'.");

						script.Boot = tokens[2] switch
						{
							"mbr" => BootKind.Mbr,
							"gpt" => BootKind.Gpt,
							"none" => BootKind.None,
							_ => throw Error($"unknown boot table '{tokens[2]}' (mbr, gpt, or none)."),
						};
						script.BootSet = true;
						break;
					}
				case "boot":
					{
						if (fragment)
							throw Error("a package fragment cannot name a boot sector.");

						var value = Setting(tokens[1..], "boot sector");
						script.BootSectorFile = Resolve(home, value, context);
						break;
					}
				case "partition":
					{
						if (fragment)
							throw Error("a package fragment cannot declare partitions.");

						if (tokens.Length < 2)
							throw Error("'partition' needs a name.");

						current = new PartitionSpec { Name = tokens[1] };
						script.Partitions.Add(current);
						break;
					}
				case "size":
					{
						current.Size = SizeSpec.Parse(Setting(tokens[1..], "size"), context);
						break;
					}
				case "offset":
					{
						current.Offset = SizeSpec.ParseAmount(Setting(tokens[1..], "offset"), context);
						break;
					}
				case "type":
					{
						RequirePartition(current, verb, context);
						current.Type = Setting(tokens[1..], "type");
						break;
					}
				case "filesystem":
					{
						RequirePartition(current, verb, context);
						var value = Setting(tokens[1..], "filesystem").ToLowerInvariant();

						if (value is not ("fat12" or "fat16" or "fat32" or "none" or "swap"))
							throw Error($"unknown filesystem '{value}' (fat12, fat16, fat32, none, or swap).");

						current.FileSystem = value;
						break;
					}
				case "label":
					{
						RequirePartition(current, verb, context);
						current.Label = Setting(tokens[1..], "label");
						break;
					}
				case "bootable":
					{
						RequirePartition(current, verb, context);
						current.Bootable = true;
						break;
					}
				case "image":
					{
						RequirePartition(current, verb, context);
						current.FillImage = Resolve(home, Setting(tokens[1..], "image"), context);
						break;
					}
				case "file":
					{
						var partition = LayoutPartition(script, ref current);
						if (tokens.Length < 3)
							throw Error("'file' needs a destination path and a source location.");

						partition.Commands.Add(new FileCommand(NormalizeDestination(tokens[1], context), Resolve(home, tokens[2], context)));
						break;
					}
				case "mkdir":
					{
						var partition = LayoutPartition(script, ref current);
						if (tokens.Length < 2)
							throw Error("'mkdir' needs a path.");

						partition.Commands.Add(new MkdirCommand(NormalizeDestination(tokens[1], context)));
						break;
					}
				case "attribute":
					{
						var partition = LayoutPartition(script, ref current);
						if (tokens.Length < 3)
							throw Error("'attribute' needs an attribute (read-only, hidden, system, archive) and a path.");

						var attribute = tokens[1].ToLowerInvariant();

						if (attribute is not ("read-only" or "readonly" or "hidden" or "system" or "archive"))
							throw Error($"unknown attribute '{tokens[1]}' (read-only, hidden, system, or archive).");

						partition.Commands.Add(new AttributeCommand(attribute == "readonly" ? "read-only" : attribute, NormalizeDestination(tokens[2], context)));
						break;
					}
				case "package":
					{
						var partition = LayoutPartition(script, ref current);
						if (tokens.Length < 2)
							throw Error("'package' needs a package name.");

						if (fragment)
							throw Error("packages do not nest - a package fragment cannot include another package.");

						var packageFolder = Path.Combine(home, tokens[1]);
						var packageScript = Path.Combine(packageFolder, "package.script");

						if (!File.Exists(packageScript))
							throw Error($"package '{tokens[1]}' has no package.script in {packageFolder}.");

						// The fragment's commands are inlined here,
						// in order, with sources resolved against
						// the package's own folder. The partition it
						// lands in is the one in scope at this line,
						// so the fragment is parsed straight into
						// that partition's command list.
						var before = partition.Commands.Count;
						ParseFragmentInto(script, partition, File.ReadAllLines(packageScript), packageFolder, tokens[1]);
						_ = before;
						break;
					}
				default:
					{
						// key=value spellings of the line settings
						var (key, value) = Pair(verb);
						if (value == null)
							throw Error($"unknown command '{verb}'.");

						switch (key)
						{
							case "name" when !fragment: script.Name = value; break;
							case "arch" when !fragment: script.Arch = value; break;
							case "profile" when !fragment: script.Profile = value; break;
							case "build" when !fragment: script.Build = value; break;
							case "size" when current == null && !fragment: script.ImageSize = SizeSpec.Parse(value, context); break;
							case "size": current.Size = SizeSpec.Parse(value, context); break;
							case "offset": current.Offset = SizeSpec.ParseAmount(value, context); break;
							case "boot": script.BootSectorFile = Resolve(home, value, context); break;
							case "type": RequirePartition(current, key, context); current.Type = value; break;
							case "filesystem": RequirePartition(current, key, context); current.FileSystem = value.ToLowerInvariant(); break;
							case "label": RequirePartition(current, key, context); current.Label = value; break;
							case "image": RequirePartition(current, key, context); current.FillImage = Resolve(home, value, context); break;
							default: throw Error($"unknown setting '{key}'.");
						}

						break;
					}
			}
		}
	}

	// Package fragments reuse the line grammar but their layout
	// commands belong to a partition the caller chose, so they
	// are parsed by a small dedicated pass rather than the main
	// one (which scopes commands by its own partition lines).
	private static void ParseFragmentInto(CompositionScript script, PartitionSpec partition, string[] lines, string packageFolder, string packageName)
	{
		for (var i = 0; i < lines.Length; i++)
		{
			var line = lines[i].Trim();

			if (line.Length == 0 || line.StartsWith("#"))
				continue;

			var context = $"package {packageName} line {i + 1}";
			var tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

			switch (tokens[0])
			{
				case "file":
					if (tokens.Length < 3)
						throw new LabException("bad-image", $"{context}: 'file' needs a destination path and a source location.");

					partition.Commands.Add(new FileCommand(NormalizeDestination(tokens[1], context), Resolve(packageFolder, tokens[2], context)));
					break;

				case "mkdir":
					if (tokens.Length < 2)
						throw new LabException("bad-image", $"{context}: 'mkdir' needs a path.");

					partition.Commands.Add(new MkdirCommand(NormalizeDestination(tokens[1], context)));
					break;

				case "attribute":
					if (tokens.Length < 3)
						throw new LabException("bad-image", $"{context}: 'attribute' needs an attribute and a path.");

					partition.Commands.Add(new AttributeCommand(tokens[1].ToLowerInvariant(), NormalizeDestination(tokens[2], context)));
					break;

				case "name":
				case "arch":
				case "profile":
				case "build":
					break; // a package's identity is its own; merging ignores it
				default:
					throw new LabException("bad-image", $"{context}: '{tokens[0]}' is not a package-fragment command (file, mkdir, attribute).");
			}
		}
	}

	private static PartitionSpec LayoutPartition(CompositionScript script, ref PartitionSpec current)
	{
		if (current != null)
			return current;

		// File commands outside any partition belong to the
		// implicit whole-image partition of a table-less image.
		current = new PartitionSpec { Name = "" };
		script.Partitions.Add(current);
		return current;
	}

	private static void RequirePartition(PartitionSpec current, string what, string context)
	{
		if (current == null)
			throw new LabException("bad-image", $"{context}: '{what}' belongs inside a partition block.");
	}

	private static string Resolve(string home, string path, string context)
	{
		var full = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(home, path));

		if (!File.Exists(full))
			throw new LabException("bad-image", $"{context}: source file not found: {full}");

		return full;
	}

	// In-image paths: separators unified, no leading separator,
	// no parent references - a path names a place inside one
	// partition's file system, never outside it.
	public static string NormalizeDestination(string path, string context)
	{
		var parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
		var clean = new List<string>();

		foreach (var part in parts)
		{
			if (part == "..")
				throw new LabException("bad-image", $"{context}: path '{path}' reaches outside the image.");

			if (part != ".")
				clean.Add(part);
		}

		if (clean.Count == 0)
			throw new LabException("bad-image", $"{context}: path '{path}' names nothing.");

		return string.Join("/", clean);
	}
}
