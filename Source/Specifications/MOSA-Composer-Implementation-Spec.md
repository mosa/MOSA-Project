# MOSA Composer — Implementation Design

Status: **architecture and class detail settled 2026-12-31; the first
build is implemented. The one-container redesign — one container,
the manifest method, numbered partitions, comment attributes — was
settled 2026-12-31 after the first build and is implemented as a
clean refactor of it.** Companion to the Composer Specification
(`MOSA-Composer-Spec.md`) and the Integration Specification
(`MOSA-Composer-Integration-Spec.md`). The Composer specification
defines the contract (packages, manifests, stages, rules); this
document defines the internal shape of the code that implements it.
The Composer specification is not changed by anything here.

## 1. The core idea

A **package is a virtualized container in memory**, not a file. The
container holds three kinds of content, in order:

- **name-value pairs** (settings),
- **commands** (`file`, `attrib`, `mkdir`, `select`),
- **files** (the payloads the commands and pairs refer to).

Everything else is a view or a transformation of
that container. There is **one container**: the caller creates it,
imports the input into it, and each stage manipulates the same
container in place and passes it on.

- **A manifest is what is in the container** — its name-value pairs
  and commands, serialized as text. It is not a separate inventory
  to keep in sync. The container has a method, `CreateManifest`,
  that serializes its current contents and puts the resulting file
  into the container as a metadata file, replacing any earlier file
  of the same name. A manifest is created **when it is needed** —
  when an artifact is persisted — and a flow that persists nothing
  may create none. In a package the file is named
  `package-specification.txt`; a specification carried into a
  later package is stored under a numbered name
  (`package-specification-1.txt`, `-2.txt`, …, in creation
  order) — the Composer specification, §5.1 rule 4.
- A **zip is one written output of the container** — a serialization,
  produced when a stage's delivery form calls for it (§4.4 of the
  Composer specification). It is not the working form.
- **Processing is manipulation**: a stage's handlers run over the
  one container, applying the Composer specification's rules through
  **add** operations (one name-value pair, one command, one file)
  and, where the stage's rules say so, removals and replacements.
  Importing a package is a bulk add of the package's contents into
  the container (the package's own container is a backing, §2 —
  importing copies its items in).
- Because the working form is in memory, **data does not need to
  persist to disk between stages**. A caller — the Lab above all —
  can run the whole chain in-process over the one container, and
  only the final deliverable is written out.

Seen whole, this is **composition**: one virtual container,
and handlers as passes over it. **Specifications and manifests are
almost identical** — the same pairs and commands in the same forms;
a specification is that content supplied as *input*, a manifest is
that content emitted as *output* — and a manifest is also an
*input*: a manifest file in a package is imported into the
container with the rest of the package's contents, which is what
carrying a manifest forward means in this design. And **the
container defines how the final image is constructed**: the image
is its materialization.

The **metadata files** — the manifests, the specification files
(the **renamed component specifications**, the image specification
the Image Builder consumed), and the files a manifest's `metadata`
entries name — are simply files in the container, flagged as
metadata. They need no copying forward: the one container already
holds them at every stage. They are never placed on the image —
when the container is written out as a package, they are written
into the package alongside the deliverable.

A container can also be **kept and re-used**: the Lab, for example,
can hold the container, swap out its kernel — or its PXE
configuration — and have a new image created from it. The container
is a working object, not only an intermediate.

## 2. Files are references until read

A file in the container is a **virtual file**: a name plus a content
source, in one of three forms:

- **raw bytes**, pushed in through the API (held in memory),
- **a reference to a file on a filesystem** (a path),
- **a reference to a file within a zip** (an archive entry),
- **a stream provided by the caller** — for example an embedded
  resource: the PXE boot programs are statically linked into the
  Lab executable and are passed and served as streams, never as
  files on disk.

The content is materialized only when a consumer actually needs it:
the virtual file provides a **stream** over its source (a memory
stream, a file stream, a zip entry stream). Stages that only carry
files forward — the System Builder above all — never read the
contents they carry.

Manifests and specification files are files in this same sense: a
container can carry the kernel package's specification it received,
under its numbered name, as a
virtual file referencing the input zip's entry, unchanged, which is
what "travels forward unchanged" means mechanically.

References live only inside a running build. **When a package
is created, the files are persisted into the zip — their contents,
never references**: a package is self-contained, and nothing in it
points back at a source that could disappear.

## 3. The core library

The virtualization components live in **one utility library**,
`Mosa.Utility.Composer`, used by the tool and by the Lab.
The library's root namespace holds the core classes below; each
stage's handlers and support classes live in a sub-namespace —
`Compiler`, `System`, and `Image` (§4, §5). Its core classes:

- **`VirtualContainer`** — the ordered content: name-value pairs,
  commands, files. Operations: `Add` (a pair, a command, a file),
  `CopyFrom` (bulk-add another container's content, in order), and
  ordered enumeration of what it holds. The "later entry wins" rules
  of the Composer specification operate over this order.
- **Two backings, one API** — what a stage is handed is a **virtual
  package**: this same content, under one API, with two
  implementations beneath it. In the **zip backing**, the package
  is a zip file and the stage reads the specification from within
  it (at the package root, §4.2 of the Composer specification). In
  the **specification-file backing**, the package is a
  specification file on disk, and every file it references is
  resolved **relative to the specification file's folder**. A
  handler consumes the virtual package without knowing which
  backing it was given; the backing decides how its file references
  resolve (a zip entry, or a path relative to the specification).
- **`VirtualFile`** — a name and a content source (bytes, filesystem
  path, or zip entry); `OpenStream()` materializes the content on
  demand.
- **Commands** — one data class per command, matching the formats of
  the Composer specification §3.1/§8.2: `FileCommand` (source,
  target), `AttribCommand` (attribute, path), `MkdirCommand` (path),
  `SelectCommand` (partition). Commands are data, not behavior: they
  are parsed from text, held in the container, serialized back to
  text for a manifest, and interpreted by the stage that consumes
  them.
- **Name-value store** — ordered pairs under the common rules (§3.1):
  case-insensitive names, split on the first `=`.
- **Serialization** — a zip reader (zip → container, applying the
  package root rule of §4.2) and a zip writer (container → zip, entry
  names with `/`). Text parse/serialize primitives for the pair and
  command line forms, shared by every manifest and specification
  format; each stage's own format (§6.1, §7.1, §8.6) is defined by
  its stage library over these primitives.
- **The `Compiler` sub-namespace** — the head handlers
  of §5 (the default handler and the manifest handler) live there:
  they stand in for the compiler stage's tail, which is not in the
  compiler itself yet.

## 4. Stage libraries and tools

There is **one library**, `Mosa.Utility.Composer` (§3): each stage's
transformation lives in its sub-namespace — `System` for Stage 2,
`Image` for Stage 3, `Compiler` for the Composer's head — and each
stage's work is driven by **one thin command-line tool** over the
library, the repo's Tool/Utility pattern — `Mosa.Tool.Composer`,
the runner as a command line (the Composer specification,
§7.2) — part of the first build, not deferred until zip packages
arrive. A stage's entry point takes:

- **the** `VirtualContainer` — the one container, which the caller
  has already imported the stage's input into (or, for Stage 1, the
  Compiler, the container it is to produce its output in),
- a **parameters object** whose fields mirror the stage's command
  line options (the Composer specification's `-platform`,
  `-specification`, `-o`/`-output`, …), so an API caller and the
  command line drive the identical code path,

and manipulates that container in place. For Stage 3, the Image
Builder, the entry point also writes the image itself, to a stream
or a file; the image package's specification is created from the container when
the artifact is persisted (§1).

- **Stage 1, the Compiler** — in its final form, the compiler emits
  its output as a container: the kernel binary as a virtual file, its
  byproducts as metadata, its settings and command line as pairs —
  the content §6.1's kernel specification records; zipping that container
  is the kernel package. In the first build the compiler is
  unchanged, and the `Compiler` sub-namespace's handlers (§5, §7.5)
  produce that container from the loose kernel file instead.
- **Stage 2, the System Builder** (the `System` sub-namespace, plus
  its tool) — input: the
  kernel container and any component containers; the merge of §7 is
  `CopyFrom` and `Add` operations in the specified order (kernel
  content first, then each component's, the carried
  specifications added as files under their numbered names); output: the system
  container, whose adds are the system package's specification.
- **Stage 3, the Image Builder** (the `Image` sub-namespace, plus
  its tool, with its own generator over the device and filesystem
  libraries, §7.7) — **v1 is limited to one
  filesystem** (one partition, as the current BootImage generator
  builds); v2's general partition model will require a **new
  generator**, not a generalization of this one. Input:
  the system container (or a kernel container/file), the image specification text, and parameters; it interprets the
  container's commands (including the layout optimization of §8
  step 4, which is a pass over the command list before anything is
  materialized), reads file contents through their streams only at
  write time, and produces the image, with the image package's specification stored
  in the final container. The Lab's injection (§8.5) is, mechanically, a set of
  adds applied to the input before this stage runs: the Lab holds
  the bootloader files and adds them to the container just before
  image creation.
- **Stage 4, the Lab Pipeline** — references the same library. The
  Lab shortcut (§10) is the chain run in-process: the one container
  passes from stage to stage with no zip written and nothing
  persisted between stages; a zip is written only where a delivery
  form or a filed artifact requires one. The standalone tools and
  the Lab are two callers of one implementation, never two
  implementations.

**The runner.** A runner drives the chain: it calls the
stage entry points in sequence, handing each stage's output
container to the next stage. The runner is a library class:
the tool (§7.8) and the Lab are its two hosts, and neither
holds sequencing logic of its own. The runner can be started at the
Compiler Stage **from the Lab**, with the same output as a
standalone run. When the Lab starts it, the Lab's injection (§8.5)
joins the Image Builder's handler chain as the Lab's own handler,
in the injection position — after the specification handler, just
before the build handler finishes the container, before the
image package's specification and the image file are written.

## 5. Handlers

A stage's work is performed by **handlers**. A handler performs
some actions on the virtual container — it adds pairs, commands, and
files — and a stage (every stage except the compiler) is a chain of
handlers applied to the container **in order**. New behavior is a
new handler in a stage's chain, not a change to the stage's shape.
The chains are **fixed per stage**: the caller's only influence is
the inputs it supplies. (In v2 the chains will probably be composed
by the caller, with the library's assistance.)

**The head of the chain** — mechanically the compiler stage's
last bit, living outside the compiler for now (in the library's
`Compiler` sub-namespace, §3):

- the **default handler** — used when only the kernel file is
  provided: it builds the kernel container from the bare file,
  determining the platform from the kernel file's ELF header and reading
  generation and build ID notes when present; a platform the caller supplies
  is advisory — a mismatch warns, and the determined platform is used;
- the **other default handler, the manifest handler** — used when
  there is a manifest file to import: it accepts the manifest file
  and inputs its contents into the virtual container.

**Stage 2, the System Builder** — its chain, in order:

1. the **input handler** (first) — accepts the previous stage's
   virtual container;
2. the **default handler** (second) — the stage's own default
   action; in the first build this is the pseudo action that adds
   `TEST.TXT`;
3. the **component handler** (last) — accepts component zip
   file(s), if provided, and adds their contents to the virtual
   container; in the first build it stands mostly as a test of the
   stage, until the stage matures and does its real work (the merge
   of Composer specification §7).

**Stage 3, the Image Builder** — the same idea, its chain in
order:

1. the **input handler** (first) — accepts the previous stage's
   virtual container;
2. the **specification handler** — accepts the image specification file, if provided, and inputs it into the
   container as requested — sizes and defaults are **not** resolved
   here;
3. the **injection handler** — accepts adds from the caller (§8.5
   of the Composer specification); the Lab injects through **its
   own handler**, which supplies its bootloader files and the
   `limine.conf` it generates;
4. the **build handler** (last) — resolves the layout over the
   final container — it is not until the build handler that sizes
   are resolved and fixed — then materializes the image and
   records the image package's specification.

**Default handlers compose.** The Image Builder also carries the
default handlers of the stages before it — the compiler head's
default handler and the System Builder's default handler — and a
**default handler of its own**, used when no image specification is
provided: it supplies the default layout (the Composer
specification's §8.1.a defaults as a handler). So the Image Builder
can run from a bare kernel file end to end, each missing stage or
specification filled in by its default handler.

## 6. What this buys

- **Re-use**: any future tool composes the stages' behavior from the
  libraries and the container API, without shelling out to the
  command-line tools or staging files on disk.
- **One rule implementation**: the merge, override, and layout rules
  live in the stage libraries, operating on containers; the command
  line, the Lab, and any future caller inherit them identically.
- **Cheap verification**: unit testing is primarily **on the
  virtual container** — build a container, run a stage's handlers,
  inspect the resulting adds. The checks of the Composer
  specification §12 run this way, without writing zips. For image
  building, the Image Builder writes the image to a **memory
  stream**, and the test inspects that stream with the filesystem
  tools (does this file exist, its exact contents, its size).
  Whether QEMU launches the image as expected is end-to-end
  testing's concern, not the unit tests'. Test fixtures are
  synthetic: a unit test's kernel is long random bytes from a known
  seed (or a known sequence) at a realistic size — a real kernel
  file is currently around 12 to 17 MB. Most tests never touch the
  disk; a test that needs real files creates them in temp, keeps
  them small, and deletes them when done.

## 7. Class and method detail — first build

Status: **draft for review.** Names are proposals in the repo's
conventions. Everything here is the first build's scope (the Integration
Specification's first-build scope): one filesystem in Stage 3, no zip
*requirement* (the zip backing is still built — it is one of the two
virtual-package backings).

### 7.1 Projects

- `Source/Mosa.Utility.Composer/` — the library: root namespace
  `Mosa.Utility.Composer`, sub-namespaces `.Compiler`, `.System`,
  `.Image`.
- `Source/Mosa.Tool.Composer/` — the thin tool.
- `Source/Mosa.Utility.Composer.xUnit/` — the unit tests.
- References: the library references `Mosa.Utility.BootImage`,
  `Mosa.Utility.FileSystem`, and `Mosa.DeviceSystem` (through
  BootImage). No reference to `Mosa.Utility.Configuration` — nothing
  in the library touches `MosaSettings` (T3).

### 7.2 Root namespace — the container and its content

```csharp
public sealed class VirtualContainer
{
    public IEnumerable<NameValueItem> NameValues { get; }   // each set keeps
    public IEnumerable<Command> Commands { get; }         // its own order
    public IEnumerable<VirtualFile> Files { get; }

    public void Add(string name, string value, string comment = null);   // a pair
    public void Add(Command command);                   // a command
    public void Add(VirtualFile file);                  // a file
    public void CopyFrom(VirtualContainer source);      // bulk add, set by set (import)

    public string GetValue(string name);                 // null when absent; names case-insensitive
    public VirtualFile GetFile(string name);            // null when absent
    public string ToManifestText();                     // serialized (§3.1 grammar)
    public VirtualFile CreateManifest(string name);     // serialize, and put the manifest
                                                        // file into the container (metadata,
                                                        // replacing any of the same name)
    public static VirtualContainer FromManifestText(string text);
}

public sealed record NameValueItem(string Name, string Value, string Comment = null);
```

The container holds **three ordered sets** — the name-value pairs, the
commands, and the files — each keeping its own order; the sets are
not interleaved. **Manifest generation writes the name-value pairs
first, then the commands, with a blank line between the two groups**
— the shape of the Composer specification's manifest examples (§6.1,
§7.1). The files are the payloads the commands reference; a file
appears in the manifest through its `file` command.

**Every item carries its comment.** A name-value pair, every
command, and every file has an optional `Comment` — the trailing
`#` comment of the line it was parsed from (§3.1 of the Composer
specification), written back on serialization, so comments
round-trip through the container.

```csharp
public abstract record Command
{
    public string Comment { get; init; }
}
public sealed record FileCommand(string Source, string Target = null, int? Partition = null) : Command;
public sealed record AttribCommand(string Attribute, string Path) : Command;
public sealed record MkdirCommand(string Path) : Command;
public sealed record SelectCommand(int Partition) : Command;
```

`VirtualFile` — a name and a content source; content materializes
only through `OpenRead()`:

```csharp
public sealed class VirtualFile
{
    public string Name { get; }
    public long? Length { get; }                        // null when the source cannot say
    public Stream OpenRead();

    public static VirtualFile FromBytes(string name, byte[] content);
    public static VirtualFile FromFile(string name, string path);
    public static VirtualFile FromStream(string name, Func<Stream> openRead);
    public static VirtualFile FromZipEntry(string name, ZipArchive archive, string entryName);
}
```

Text format support (the §3.1 grammar of the Composer specification,
shared by every manifest and specification format):

```csharp
public static class SpecificationText
{
    public static IReadOnlyList<ContainerItem> Parse(string text);   // pairs + commands
    public static string Write(IEnumerable<ContainerItem> items);
    public static bool TryParseCommand(string line, out Command command);
}
```

### 7.3 Root namespace — virtual packages (the two backings)

```csharp
public abstract class VirtualPackage
{
    // Reads the specification this package carries (at its root) and
    // returns the container it describes; file references in that
    // specification resolve through this package's backing.
    public abstract VirtualContainer ReadContainer();
    public abstract VirtualFile ResolveFile(string name);   // null when absent
}

public sealed class ZipVirtualPackage : VirtualPackage
{
    public ZipVirtualPackage(string path);
    public ZipVirtualPackage(Stream stream);
    // Root rule (§4.2 of the Composer specification) applied on open.
}

public sealed class SpecificationVirtualPackage : VirtualPackage
{
    public SpecificationVirtualPackage(string specificationPath);
    // References resolve relative to the specification file's folder.
}

public static class ZipPackageWriter
{
    public static void Write(VirtualContainer container, Stream stream);
}
```

### 7.4 Handlers

A handler applies its actions to **the container** — the one
container the caller owns. Importing an input package is done by
the caller before the chain runs (a bulk add of the package's
contents); it is not a handler.

```csharp
public abstract class ContainerHandler
{
    public abstract void Apply(VirtualContainer container);
}
```

Each stage is a facade that runs its fixed chain over the
container:

```csharp
public static void RunChain(VirtualContainer container, params ContainerHandler[] chain);
```

(One helper on a small `HandlerChain` class is enough; the chains
themselves are written out in each stage's facade, in order, so the
order is visible in one place.)

### 7.5 `Compiler` sub-namespace — the Composer's head

For x86 and x64, the linked ELF has a `.note.gnu.property` note owned by
`GNU`, type 5, with `GNU_PROPERTY_X86_FEATURE_2_NEEDED` (`0xc0008001`).
Its 32-bit value is `1 << 1` for Core2, `1 << 2` for SandyBridge, or
`1 << 3` for Haswell. `Base` and `Modern` resolve to Core2 and Haswell.
The V2 value is the closest floor for SandyBridge, not a complete list of
its CPU features. ELF64 property entries are padded to eight bytes.

A `.note.mosa` section carries ELF notes owned by `MOSA`: type 0 has the
32-bit format version 1, and type 1 is the exact generation name `Core2`,
`SandyBridge`, or `Haswell`. Each note has the usual four-byte name and
descriptor padding. Other targets do not currently emit these two sections.
All targets emit a `.note.gnu.build-id` note owned by `GNU`, type 3, with
20 SHA-1 bytes calculated over the final ELF with that descriptor zeroed.

Composer scans `SHT_NOTE` sections in the actual kernel, including the file
named by a package's `kernel=`. It maps those generation names to `base`,
`sandybridge`, and `modern`, and writes the build ID as lowercase hex. A
package's `generation=` or `buildid=` is a fallback only if the corresponding
note is absent; a disagreement warns and the note wins. Unknown generation
names and MOSA versions newer than 1 yield no generation, without an error;
unknown MOSA note types are ignored. Both pairs travel to output package
specifications and cannot be supplied by components or image specifications.

```csharp
public sealed class KernelFileHandler : ContainerHandler
{
    // The default handler. Adds kernel={filename} and platform= pairs
    // and the kernel as a file (a reference to the loose file).
    // Platform: determined from the kernel file's ELF header (the
    // machine field: EM_386 x86, EM_X86_64 x64, EM_ARM arm32,
    // EM_AARCH64 arm64, EM_RISCV riscv64). The explicit value when
    // given is advisory: a mismatch warns, and the determined
    // platform is used. When the header names no known platform, no
    // platform= pair is placed; Stage 3's resolution fails there.
    // ELF note sections supply optional generation= and buildid= pairs;
    // the kernel content itself stays a reference.
    public KernelFileHandler(string kernelPath, string platform = null);
    public override void Apply(VirtualContainer container);
}

public sealed class ManifestFileHandler : ContainerHandler
{
    // The other default handler: imports a manifest file's items
    // into the container.
    public ManifestFileHandler(string manifestPath);
    public ManifestFileHandler(TextReader reader);
    public override void Apply(VirtualContainer container);
}
```

### 7.6 `System` sub-namespace — Stage 2, the System Builder

```csharp
public sealed class SystemBuilderOptions
{
    public string Platform { get; set; }        // -platform; advisory — checked against the determined platform, never a source
    public string OutputFile { get; set; }      // -o / -output (the tool's concern)
}

public sealed class SystemBuilder
{
    // The fixed chain, run over the caller's one container (whose
    // input the caller has already imported): DefaultSystemHandler
    // -> ComponentHandler (when component packages are given).
    // The container is manipulated in place; nothing is returned.
    public void Build(
        VirtualContainer container,
        IReadOnlyList<VirtualPackage> components = null,
        SystemBuilderOptions options = null);
}

public sealed class DefaultSystemHandler : ContainerHandler
{
    // The stage's default action in the first build (T2's pseudo
    // action): adds TEST.TXT at the root, content "This is a test
    // file." (bytes, through VirtualFile.FromBytes).
    public override void Apply(VirtualContainer container);
}

public sealed class ComponentHandler : ContainerHandler
{
    // For each component package, in order: reads its container and
    // copies it in; the component's specification file is added
    // renamed package-specification-{n}.txt (Composer
    // specification §5.1 rule 4). Mostly a test of the stage in v1.
    public ComponentHandler(IReadOnlyList<VirtualPackage> components);
    public override void Apply(VirtualContainer container);
}
```

### 7.7 `Image` sub-namespace — Stage 3, the Image Builder

The layout model the build handler produces — concrete values
only (T3); the size grammar is parsed and resolved there, at the
last step, over the final container — after the specification
handler and any injection handler have run:

```csharp
public sealed class ImageLayout
{
    public string DiskType;              // "mbr" | "gpt"
    public string Platform;
    public long DiskSize;                // bytes, resolved
    public byte[] BootCode;              // null = all zeros
    public IReadOnlyList<PartitionLayout> Partitions;
}

public sealed class PartitionLayout
{
    public int Index;                    // 0-3; the partition's identity
    public string Name;                  // partition-name-{index}; the GPT partition name, descriptive only
    public long Size;                    // bytes, resolved (FAT32 minimum applied)
    public long? Offset;                 // bytes; null = sequential
    public string Type;                  // friendly name or raw GUID / hex byte
    public string FileSystem;            // "fat32" in v1
    public string Label;                 // truncated to 11 characters
    public bool Bootable;
}
```

```csharp
public sealed class ImageBuilderOptions
{
    public string Platform { get; set; }        // -platform; advisory — checked against the determined platform, never a source
    public string SpecificationFile { get; set; } // -specification
    public string OutputFile { get; set; }      // -o / -output (the tool's concern)
}

public sealed class ImageBuilder
{
    // The fixed chain, run over the caller's one container (whose
    // input the caller has already imported): SpecificationHandler
    // (or DefaultImageHandler when no specification is given) ->
    // InjectionHandler (when the caller supplies one) -> BuildHandler.
    // Writes the image to the output stream; the container is
    // manipulated in place.
    public void Build(
        VirtualContainer container,
        ImageBuilderOptions options,
        Stream output,
        ContainerHandler injection = null);
}

public sealed class SpecificationHandler : ContainerHandler
{
    // Inputs the §8.2 specification (from a virtual package or a
    // file) into the container as requested: its pairs and commands,
    // unresolved. Resolving the layout is the build handler's work.
    public SpecificationHandler(VirtualPackage specification);
    public override void Apply(VirtualContainer container);
}

public sealed class DefaultImageHandler : ContainerHandler
{
    // The Image Builder's own default handler: supplies the §8.1.a
    // defaults (one bootable FAT32 partition, label mosa, GPT
    // unless x86) as requested values when no specification is
    // provided. The build handler resolves them like any other
    // requested values.
    public override void Apply(VirtualContainer container);
}

public sealed class BuildHandler : ContainerHandler
{
    // Resolves the layout from the final container — relative
    // sizes (+N, rest, omitted) against the container's actual file
    // sizes, defaults (§8.1.a) where the container is silent, the
    // override precedence applied in chain order — and fixes it.
    // Then materializes: resolves the final file layout (the §8
    // step 4 optimization — last target wins, each target written
    // once, compared case-insensitively) and hands the resolved
    // layout and files to the generator below. Records the build
    // into the container as built (the final pairs and the placed
    // layout); the image package's specification file is created from the
    // container at persist time (CreateManifest, §7.2).
    public BuildHandler(Stream output);
    public ImageLayout Layout { get; }          // valid after Apply
    public override void Apply(VirtualContainer container);
}

public static class ImageGenerator
{
    // The Image Builder's own generator — not BootImage's
    // Generator.Create. The Composer needs its own generate method
    // in any case: BootImage's generator is filename-based (its
    // block driver opens a path, and its Limine deployment re-opens
    // the image by filename), while this one writes to a stream
    // from the start, and nothing in the Composer uses
    // MosaSettings. It builds on the device and filesystem
    // libraries (the partition and FAT device pieces, and
    // BootImage's sizing/GPT helpers where they fit) — v1: the
    // first partition only.
    public static void Generate(
        ImageLayout layout,
        IReadOnlyList<ResolvedFile> files,
        Stream output);
}

public sealed record ResolvedFile(string TargetPath, VirtualFile File, FatAttributes Attributes);

[Flags]
public enum FatAttributes { None = 0, ReadOnly = 1, Hidden = 2, System = 4, Archive = 8 }
```

The generator reads each virtual file's stream at write time — the
only place content is materialized.

### 7.8 The tool

`Mosa.Tool.Composer` is a `Program.Main` that parses the single-dash
arguments (the Composer specification, §7.2) and hands them to the
library's **runner** (§4). The runner creates the container
and imports the `-kernel` input into it (a virtual package — zip or
specification file — or a bare kernel file through the head
handlers), places the `kernel=` and `platform=` pairs at the front,
places each component when the System stage runs and the
`-specification` when the Image stage runs, calls the facades, and
produces exactly the outputs the parameters ask for: the image
file when `-image` is given, the package when `-o` is given —
creating the stage's manifest from the container (`CreateManifest`)
before a package is written via `ZipPackageWriter`. On failure,
the runner records the error in the container as an `error.txt`
metadata file, still writes any package `-o` asked for (so the
failure travels with the record set), and reports the error; the
tool prints it and exits 1. Exit code 0 on success. No sequencing
logic lives in the tool — the Lab hosts the same runner
in-process, with its own inputs and output handling.

**The input's stage is the caller's declaration, never a package
property.** Nothing in a package says which stage produced it: a
minimal kernel package and a minimal system package can be
identical in specification and contents, and no reader infers the
stage from them. The runner therefore takes the input's stage
from its caller — the tool from the input's position among its
parameters, the Lab by declaring what it stored — and sequences
from there. A caller that declares no stage hands the runner a
kernel package: that is the default, and it is the only default.
A host that stores packages (the Lab) always declares the stage
of what it hands in.

### 7.9 Unit tests (xUnit, repo pattern)

- `VirtualContainerTests` — add/copy order, case-insensitive names,
  manifest text round-trip (`ToManifestText`/`FromManifestText`);
  `CreateManifest` (creates the file as metadata; a second call
  replaces it); comment attributes round-tripping on pairs,
  commands, and files.
- `SpecificationTextTests` — the §3.1 grammar: `#` at a token
  boundary, first-`=` split, `attrib` shortening, comment capture
  and blank-line handling; the numbered-partition pairs and the
  `file [{index}]` form.
- `VirtualPackageTests` — both backings read the same specification
  to the same container; the zip root rule (root, single subfolder,
  malformed); specification-relative resolution. Real files only
  here: temp folder, small, deleted on dispose.
- `CompilerHandlerTests` — the default handler: platform from the
  kernel's ELF header (all five machine values); an explicit
  platform that disagrees warns, and the determined platform is
  placed; a kernel whose header names no known platform gets no
  `platform=` pair; the kernel file carried as a reference (only
  its header is read). The manifest
  handler: a manifest's items imported in order (pairs, commands,
  file and metadata lines), comments and blank lines ignored.
- `SystemBuilderTests` — the chain: kernel-only in, TEST.TXT added
  with its exact content; a component package's files copied in
  after, its specification renamed; later target wins.
- `ImageBuilderTests` — the specification handler's resolution
  (concrete sizes out; `+N` against a seeded kernel's real length;
  FAT32 minimum; label truncation); the build handler's layout
  resolution (same target twice → written once, last wins); the
  image built to a **memory stream** and read back with the
  filesystem tools: kernel at the root, TEST.TXT present with exact
  contents and size, label as specified.
- Fixtures: `SeededKernel` (deterministic random bytes, known seed,
  configurable length up to the realistic 12–17 MB, produced as a
  stream — never written to disk by default; an ELF-header variant
  names a chosen machine value for the platform tests) and `TempFolder`
  (creates under `Path.GetTempPath()`, deletes on dispose).
