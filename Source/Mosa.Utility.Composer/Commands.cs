// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Composer;

/// <summary>
/// A command item of specification or manifest content.
/// </summary>
public sealed record CommandItem(Command Command) : ContainerItem;

/// <summary>
/// A layout or file command. Commands are data: they are parsed from text,
/// held in the container, serialized back to text, and interpreted by the
/// stage that consumes them. Every command carries the comment of the line
/// it was parsed from, if any (Composer specification §3.1).
/// </summary>
public abstract record Command
{
	/// <summary>
	/// The trailing comment of the command's line, or null when it had none.
	/// </summary>
	public string Comment { get; init; }
}

/// <summary>
/// file [{partition}] {source} {target} — places a file; the target is
/// optional and defaults to the source's relative location and filename.
/// The bracketed partition number is optional; without it, the file goes
/// into the selected partition.
/// </summary>
public sealed record FileCommand(string Source, string Target = null, int? Partition = null) : Command;

/// <summary>
/// attribute {attribute} {path} — sets a FAT attribute on a file
/// (read-only, hidden, system, archive).
/// </summary>
public sealed record AttribCommand(string Attribute, string Path) : Command;

/// <summary>
/// mkdir {path} — creates a folder.
/// </summary>
public sealed record MkdirCommand(string Path) : Command;

/// <summary>
/// select {partition} — selects the partition, by number, that the
/// following file commands go into.
/// </summary>
public sealed record SelectCommand(int Partition) : Command;

/// <summary>
/// metadata {filename} — names a metadata file of a package (kernel manifest, §6.1).
/// </summary>
public sealed record MetadataCommand(string FileName) : Command;
