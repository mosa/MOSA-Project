// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Pipeline;

/// <summary>
/// A command item of specification or manifest content.
/// </summary>
public sealed record CommandItem(Command Command) : ContainerItem;

/// <summary>
/// A layout or file command. Commands are data: they are parsed from text,
/// held in the container, serialized back to text, and interpreted by the
/// stage that consumes them.
/// </summary>
public abstract record Command;

/// <summary>
/// file {source} {target} — places a file; the target is optional and
/// defaults to the source's relative location and filename.
/// </summary>
public sealed record FileCommand(string Source, string Target = null) : Command;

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
/// select {partition} — selects the partition the following file commands go into.
/// </summary>
public sealed record SelectCommand(string Partition) : Command;

/// <summary>
/// metadata {filename} — names a metadata file of a package (kernel manifest, §6.1).
/// </summary>
public sealed record MetadataCommand(string FileName) : Command;
