# MOSA Composer Specification

Status: **settled 2026-12-30**. No open items.

Placement: this specification covers the build tooling chain — the compiler
(`Mosa.Tool.Compiler`), the system builder, the image builder, and the hardware
lab (`Mosa.Tool.Lab`). Its home is alongside the other MOSA specifications
in `Source/Specifications/`.

Companion documents: `MOSA-Boot-Spec.md` (bootloader contracts, boot
options, the Lab/PXE boot path) and the Lab controller specifications —
`MOSA-Lab-Controller-Protocol-Spec.md` and
`MOSA-Lab-Controller-Implementation-Spec.md` (device folders, composition,
the run protocol). This specification defines the artifact chain that feeds
those; it does not restate them.

## 1. Purpose

MOSA is built by composing, in four stages:

```
Compiler ──► System Builder ──► Image Builder ──► Lab Pipeline
```

Each stage consumes a specification and the previous stage's artifact,
performs a defined transform, and produces the next artifact. Artifacts are
packages (zip files) with a text specification, so every artifact that reaches the
Lab can be traced back through the chain: what it was built from, with what
settings, and what it contains.

The Lab can also short-circuit the chain: it accepts a kernel package (or
just the kernel binary) and builds an image itself, using defaults in place of
Stages 2–3 (§10).

## 2. Scope and model

| Stage | Tool | Specification input | Artifact output |
|---|---|---|---|
| 1 | Compiler | Compiler settings, boot options | Kernel binary / kernel package |
| 2 | System Builder | Component packages | System package |
| 3 | Image Builder | Kernel, or system package; image specification | Image file / image package |
| 4 | Lab Pipeline | Device selection, checks file | Run result (pass/fail + log) |

Out of scope: the compiler's code generation, the component specification's
component model in detail, the image's partition/filesystem design in detail,
and the Lab's device/run protocol. Each belongs to its own specification; this
document defines the contracts between them: artifact forms, package layout,
specifications, and stage behavior.

## 3. Definitions

- **Package** — a zip file containing an artifact's files and its specification.
- **Loose file** — an artifact delivered as a single file outside any package
  (the kernel binary; the image file).
- **Specification** — `package-specification.txt`, the text file at a
  package's root describing the artifact: its inputs, outputs, and
  contents (§5). Every package's specification carries this same
  name; what distinguishes one package's specification from
  another's is its format and contents, which are per stage
  (§6.1, §7.1, §8.6). No stage requires a filename of its own.
- **Package root** — the folder inside a zip in which the specification and the
  artifact's files are looked up (§4.2).
- **Bootloader** — the program that loads the kernel and starts it.
  Which bootloader an environment requires is a property of that
  environment: the Image Builder does not choose one — when the Lab
  runs the build, it injects the necessary bootloader files (§8.5).
- **Boot program** — the file provided by PXE/TFTP to start a
  network boot: `BOOTX64.EFI` or `BOOTAA64.EFI` for UEFI,
  `limine-bios-pxe.bin` for BIOS. It is served to the device, never
  placed on the image.
- **Bootloader files** — the bootloader's binaries placed on the
  image's filesystem (for example `BOOTX64.EFI`, the UEFI fallback
  boot application, at `\EFI\BOOT\`). The same binary can be a
  boot program when PXE serves it and a bootloader file when it is
  placed on an image: the name follows the role, not the binary.
- **Component package** — a zip package supplying one component to the
  System Builder. It contains a `package-specification.txt` within
  it, at its package root, identifying the files that component
  contributes (see below). Its specification is its only descriptive
  file. More than one component package may be
  provided to the System Builder, in v1 as well.
- **System** — the combination of all the component packages. In v2
  there may be conditions to include or exclude a package, in full or
  in part; that is for a later specification.
- **Component specification** — the `package-specification.txt`
  inside a component package, at its package root. It identifies
  the files that component contributes to the system (§8.4). The
  System Builder may also be given **no** component package at all —
  the kernel-only case (§7.1).

### 3.1 Specification formats

Every specification is **plain text — no
JSON anywhere in the chain** (the Lab rulings of 2026-12-29: composition
is a text specification, not JSON, and the Lab's specifications are text files).

There is no single format shared by all the specifications: **each
specification has its own defined format** — name=value pairs, a
command format, or a mix. The image specification is a
mix: its settings are name=value pairs and its file layout is commands
(§8.2).

Rules common to all of them: every specification may contain
`#` comments and blank lines — a `#` starts a comment only at a
token boundary (preceded by whitespace, or at the start of a line),
so a filename may contain `#`. A comment that trails a line is
**part of that line's item**: every name-value pair, every command,
and every file carries its comment as an attribute, and the comment
is written back when the item is serialized — comments survive
being carried through the container. A comment on its own line, and
blank lines, are ignored. Names are case-insensitive; a name=value line is split on the **first** `=` —
the value may itself contain `=`. There is no escape mechanism in
any format, and a filename may not contain a quote character. All
specification files are UTF-8 text, and CRLF and LF
line endings are both accepted. Paths in specifications
use `\`; zip entry names use `/` (§4.1), and the builders
translate between the two. The `attribute` command may be shortened
to `attrib`.

| Input | Format |
|---|---|
| Compiler settings, boot options (Stage 1) | The existing forms — compiler settings and the baked-in boot-options string (`MOSA-Boot-Spec.md` §7). Referenced, not redefined here |
| `package-specification.txt` in a component package (Stage 2) | The component specification format (§8.4): name=value lines plus the `file` / `mkdir` / `attribute` layout commands. It lives inside a component package and identifies the files that component contributes (§7) |
| Image specification (Stage 3) | The **image specification**: the format defined in §8.2 of this specification — image settings (**`disktype=`**, **`disksize=`**, **`bootcode=`**), numbered partition pairs (§8.2), and the `file` / `mkdir` / `attribute` layout commands. (Its starting point was the Lab specification's §13.3 form.) It is a specification, not a script. The composition module executes it standalone, without the Lab services — that module is what Stage 3 runs |
| Checks file (Stage 4) | The existing checks-file format (Launcher validation, Plan 24; consumed by the Lab). Referenced, not redefined here |

The specification for Stage 3, the Image Builder, is a **single
file**: it reaches the Builder through a command line option that
names the specification's filename.

## 4. The package container

### 4.1 Container format

Packages are zip files, created and read with the standard .NET
`System.IO.Compression` facilities. A package holds multiple files. No
encryption, no split volumes. Zip entry names use `/` as the path
separator (the zip standard); specifications use `\`
(§3.1), and the builders translate between the two.

### 4.2 Package root lookup

A consumer looks for the specification — and, relative to it, the artifact's other
files — in the **package root**, determined as follows:

1. If the specification is at the zip's root, the root is the package root.
2. Otherwise, if the zip's root contains **only a single subfolder and no
   files**, that subfolder is the package root.
3. Otherwise the package is malformed and the consumer fails with an error
   naming the file it looked for.

This rule exists so that packages produced by hand (for example, zipping a
folder in a file manager, which wraps the contents in a folder named after
the archive) are accepted without repacking.

### 4.3 Folders inside a package

Folders inside a package are permitted. The **system package**
(§7) uses them: its components can contain files with the same
names, and folders keep those apart.

### 4.4 Delivery forms and defaults

The delivery form is the **zip package**. There are exactly two
exceptions, both loose single files: the **kernel binary** (Stage 1)
and the **final image** (Stage 3). No other loose delivery exists —
in particular the System Builder delivers only the zip system
package, and there is no "both" form.

| Stage | Delivery form |
|---|---|
| 1 Compiler | zip kernel package, or the loose kernel binary |
| 2 System Builder | zip: system package |
| 3 Image Builder | zip image package, or the loose final image |
| 4 Lab Pipeline | consumes either form |

## 5. Specifications

### 5.1 Common rules

1. The stages work on **one container** (the implementation design's
   virtual container): each stage manipulates the same container —
   adding name-value pairs, commands, and files — and passes it on.
   There is no per-stage container and no copying between stages.
2. **A package's specification is what is in the container**: a text
   serialization of the container's contents — its name-value pairs
   and commands — at the moment the specification is created, in
   its stage's format
   (plain text, human-readable and diffable; §6.1, §7.1, §8.6 — the
   formats are not all the same). A specification claims nothing the
   container does not hold, because it is the container, written out.
3. A specification is created **when it is needed** — when a stage's
   artifact is persisted, as a package. Creating one puts the
   `package-specification.txt` file into the container, as a metadata file; creating it
   again replaces the earlier one. A flow that
   persists nothing (the Lab shortcut, §10) may create no specification
   until an artifact is filed.
4. Every package's specification is named
   `package-specification.txt` — no stage has a filename of its
   own. A package contains **every specification created up to
   that point**: its own, unnumbered, and the earlier
   specifications carried forward as metadata, renamed
   `package-specification-1.txt`, `package-specification-2.txt`,
   and so on, in the order the specifications were created. A
   system package therefore contains its own specification and the
   kernel package's, carried as `package-specification-1.txt`
   (when Stage 1 created one); an image package contains its own
   and every earlier one — the kernel's, the components', and the
   system's, numbered in creation order. A consumer reads the
   package's own specification — the unnumbered file — and can
   verify an artifact's whole provenance from the package alone.
   (A loose kernel has no specification — nothing is
   missing in that case.)
5. **Metadata files** — the specifications (a package's own and the
   numbered carried ones), the
   files a specification's `metadata` entries name (§6.1), and an
   **`error.txt`** recording a failure — are files
   in the container like any others, with one difference: they are
   records, kept for post-mortem. They are written into every
   package the container is persisted as, and they are never placed
   on the image. The carried specifications (rule 4) and the
   image specification the Image Builder consumed (§8.2, copied into
   the container under the name it was given) are metadata files. A
   run that fails records the error in the container as the
   `error.txt` metadata file, holding the error's text — so a
   package written from that container carries the failure in its
   record, and a kept container (the Lab's, §9) holds it for
   post-mortem.

Each stage's specification format is defined in its stage's section:
the kernel package's in §6, the system package's in §7,
the image package's in §8.

## 6. Stage 1 — Compiler

**Inputs:** source code (x86 / x64), compiler settings, boot options.

**Process:**
1. Compile and link.
2. Bake the boot options into the binary (per `MOSA-Boot-Spec.md`: baked-in
   options are read first at boot and cannot be overridden by a command line).
3. Write the kernel package's `package-specification.txt` (§6.1), recording inputs and outputs.
4. Emit the artifact as a zip package (§4.4), or as the loose kernel
   binary — the §4.4 exception for Stage 1.

**Kernel package contents** (when delivered as a zip):
- the kernel image,
- all additional linked files named in the specification,
- any metadata files, as their own entries, separate from the kernel files,
- `package-specification.txt`.

The kernel binary alone remains a valid minimal artifact: a consumer that
receives it loose needs no package and no specification to boot it (the Lab
shortcut, §10, depends on this).

### 6.1 The kernel package's package-specification.txt

Written by the compiler. Its format is a mix — name=value lines for
the kernel itself, command-like lines for its files:

- **`kernel={filename}`** — **required**: the kernel file name (the image
  the bootloader loads).
- **`platform={platform}`** — **required**: platform type (for example
  `x86`, `x64`).
- **`generation={generation}`** and **`buildid={hex}`** — optional kernel
  metadata. The ELF notes take precedence when present; these pairs are
  fallbacks for kernels that do not carry the corresponding notes (§8.1).
- `file {source} {target} # comment` — the same `file` command as in
  every other specification — the `file` command is
  handled the same for every stage: an additional file that belongs
  with the kernel (a linked file), each with a `#` comment saying
  what it is. The target may be omitted, and then the file keeps its
  source's name and relative place; repeats, one per file.
- `metadata {filename} # description` — the names of metadata files
  included in the package (kept separate from the kernel files), each
  with a `#` description; repeats, one per file.
- `setting {name}={value}` — a recorded setting: the optimization
  level(s) the kernel was built with, the compiler settings, and the
  other recorded inputs (source identity, boot options).
- **`cmdline={original command line}`** — the command line the compiler
  was invoked with.

**Example:**

```text
kernel=mosa.bin
platform=x86

file library-boot.obj # additional one time code for boot

metadata map.txt # link map
metadata debug.txt # debug info

setting optimization=o9

cmdline={original command line}
```

The two required lines are the minimum a consumer needs to use the
kernel: which file to load, and for which platform.

## 7. Stage 2 — System Builder

**Inputs:**
- the kernel: a kernel package, or the loose kernel binary. **If only the
  kernel file is provided (no package), the System Builder assumes that
  file is the only kernel file: there is no specification, no additional linked
  files, and no metadata, and it puts the kernel file at the root of the
  system package, as-is. In that case there is also no
  kernel `package-specification.txt` to carry forward into the system package. The
  platform is determined from the kernel file itself (§8.1), and the
  Builder records it in the system package's specification.**
- component packages: zips, each containing a
  `package-specification.txt` within it (at its package root)
  identifying the files that component contributes.

**Process:**
1. Open each component package and read the `package-specification.txt`
   within it (located by the package root rule, §4.2).
2. Include what each component specification identifies. **v1 inclusion
   rule: there are no optional components — every file a component
   package's specification identifies is included.** Optional components
   are deferred to v2. If no component packages are provided at all, the
   Builder falls back to the kernel-only case (§7.1): the system
   package's specification carries forward the kernel, the platform, any
   determined generation and build ID, and the kernel specification's file
   entries. For a loose kernel, the specification names the kernel and its
   determined platform and optional metadata (§8.1).
   There is **no compatibility check**: everything is processed in
   order — component packages in the order they are provided, each
   specification read top to bottom, files in order.
3. Merge: the **kernel** and the **platform** carry over from the
   kernel package's specification — both are required — along with the
   resolved generation and build ID when available (§8.1). The kernel
   specification's `file` entries carry into the system specification first;
   then all the `file`, `mkdir`, and `attribute` entries from the
   component specifications are combined in. The component specifications'
   **`disktype=`** / **`disksize=`** / **`bootcode=`** pairs (§8.4) are carried
   into the system package's specification as well, in order — a later component's
   value replaces an earlier one. Comments are kept — a comment is
   an attribute of its item (§3.1).
4. Write the system package's `package-specification.txt` (§7.1), including the combined `file`,
   `mkdir`, and `attribute` entries.
5. Zip the package.

**System package contents:**
- the kernel and its files,
- all included components and their files, as their specifications
  identify them,
- the kernel's metadata files — the files the kernel specification's
  `metadata` entries name — copied forward automatically (§5.1),
- `package-specification.txt` — the system package's own
  specification — and the specifications carried forward under
  their numbered names (§5.1 rule 4): the kernel package's as
  `package-specification-1.txt`, then the component specifications
  in the order the packages were processed.

The system package is the one package that may use folders (§4.3): components
can contain files with the same names, and folders keep them apart.

### 7.1 The system package's package-specification.txt

Written by the System Builder. Its format mirrors the component
specification's (§8.4) — name=value lines for the kernel itself,
command-like lines for its files:

- **`kernel={filename}`** — **required**: the kernel file name in the
  system package, carried over from the kernel package's
  specification. The System
  Builder may rename the kernel file as it packages it — so this
  line, not the kernel specification's, is the authoritative name for the
  file as it exists in the system package (see §8.1, dependency 1).
- **`platform={platform}`** — **required** when a kernel specification
  exists: platform type, carried over from the kernel package's specification.
  For a loose kernel file, it is the platform determined from the
  kernel file itself (§8.1).
- **`generation={generation}`**, **`buildid={hex}`** — optional values
  resolved from the kernel notes or, if absent, the input specification (§8.1).
- **`disktype={mbr|gpt}`**, **`disksize={size}`**, **`bootcode={file}`** — the
  component specifications' pairs (§8.4), carried in by the merge
  (§7 step 3) when any component sets them. At Stage 3, the Image
  Builder, they override the image specification's
  values.
- `file {source} {target}` — a file in the system package;
  repeats, one per file; the target is named when it differs from
  the source. Together the `file` lines are the package's full
  file inventory.
- `mkdir {path}` — a folder in the system package.
- `attribute read-only {filename}` — sets an attribute on a file; the
  attribute vocabulary is the FAT set (read-only, hidden, system,
  archive).

The `file` / `mkdir` / `attribute` lines are the merge of §7 step 3: the
**combined list** — the kernel's files first, then every file,
folder, and attribute from the component packages, in order.
Together the `file` lines are the package's full file inventory.
Comments are kept — a comment is an attribute of its item (§3.1).

**Example:**

```text
kernel=mosa.bin
platform=x86

file mosa.bin
file library-boot.obj # additional one time code for boot
mkdir extras
file extras\resource.bin
attribute read-only extras\resource.bin
```

**Kernel-only case:** if no component packages are provided at all,
the System Builder packages just the kernel. The
`package-specification.txt` it writes carries forward the kernel, the
platform, and the kernel specification's file entries — everything the
merge (§7 step 3) would carry, with no component entries added.
For a loose kernel, the specification contains **`kernel={kernel filename}`**,
**`platform={platform}`**, and any generation and build ID determined from the
kernel file (§8.1). The **`kernel=`** line names the package's only kernel file.

### 7.2 Command line

The stages are run by one tool, **Mosa.Tool.Composer** — the
runner as a command line. Its parameters are placements
into the one container (§5.1): the **`kernel=`** and
**`platform=`** pairs at the front, the components placed when
this stage runs, the image specification when Stage 3 runs (§8.7).

```text
Mosa.Tool.Composer -kernel {file} -platform {platform} -image {image name} -o {package.zip} {component} {component} ...
```

- `-kernel {file}` — the input: a loose kernel file, a kernel
  package, or a system package. The stage the run starts at is
  discovered from the input. `-kernel` and `-platform` are
  **optional**: the tool validates nothing up front — a value a
  stage needs and cannot resolve fails that stage, at that time
  (the kernel and the platform, at Stage 3's dependency
  resolution, §8.1; the Lab, §9, likewise).
- `-platform {platform}` — an advisory platform. The platform is
  determined from the kernel — a package's specification, or the kernel
  file itself (§8.1) — and no command line value is required.
  When given and it disagrees with the determined platform, the
  run warns and proceeds with the determined platform: it never
  overrides, and the disagreement never fails the run.
- Each trailing argument is a **component**: a component package
  (`.zip`) or a bare component specification file (`.txt`). The
  file's name does not matter — `component.zip` and `package.zip`
  are the same thing to the tool; only the form (package or bare
  specification) and the contents count.
- The outputs follow the parameters given: **no `-image`, no image
  file is built** — the run stops at this stage; **no `-o`, no
  package is written**. `-o {package.zip}` names the package;
  `-image {name}` names the image to build (§8.7). A run that stops
  at this stage produces the system package at `-o`. When a run
  fails and `-o` names a package, the package is still written —
  with the failure recorded in it as `error.txt` (§5.1) — and the
  tool still reports the error and exits non-zero.

## 8. Stage 3 — Image Builder

**Inputs:**
- a **kernel** — a kernel package, or the loose kernel binary — **or a
  system package**, which now includes the kernel (§7). A kernel given
  directly is treated by the kernel-only behavior (§7.1, §7): it is the
  whole system content,
- an **image specification**: a single file, named by a
  command line option; it carries the image size and partitioning,
  filesystem type, and file placement. (In v2 the image specification
  may be split into two files: a **disk specification** and a
  **partition specification**.) **The specification is
  optional:** if none is provided, the Builder uses the default
  specification below, and the §8.1.a defaults apply. The minimum
  dependency set (§8.1) must still resolve — the kernel image and the
  platform: from the package (system or kernel), or, for a kernel given
  directly, the platform determined from the kernel file itself.

  The **default specification** used when none is provided is a single boot partition:

  ```text
  disktype=gpt
  bootcode=

  partition-name-0=boot
  partition-size-0=+5M
  partition-filesystem-0=fat32
  partition-label-0=mosa
  partition-bootable-0=true
  ```

  `disktype` is `mbr` instead when the platform is x86 (§8.1.a).
  `bootcode` is blank, so the boot code area is all zeros (§8.1.a).
  The
  partition's `+5M` size is the contents plus 5 MiB of headroom.

**Process:**
1. **Resolve the minimum dependency set.**
   a. **Kernel image and platform** — the minimum set itself: the
      kernel image, and the platform it was built for.
   b. **Package** — when the input is a package, the package must
      contain both: the kernel image, and the platform as its
      `package-specification.txt` records it.
   c. **Kernel** — when the input is only the kernel file, the
      platform is determined from the kernel file itself (§8.1).
   d. **Everything else** — if not provided, it can be defaulted
      (§8.1.a).
   e. **Overrides** — **`disktype=`**, **`disksize=`**, and **`bootcode=`** values
      carried in the system package (set by a component specification,
      §8.4) override the image specification's values;
      the Builder uses these instead.

   Settings are resolved in one order, each level overriding the one
   before it: the defaults (§8.1.a); the image specification; the component pairs carried in the system package
   (§8.4); and the Lab's injection (§8.5).
2. Create the image at the specified size and partition it.
3. Format the filesystem(s).
4. **(Optional) Optimize the layout.** Before anything is written,
   resolve overwrites in the final layout: where two entries name
   the same target, the earlier entry is ignored — so each
   target is written exactly once, and the last entry wins.
   Targets are compared case-insensitively, as the filesystem is:
   two targets that differ only in case are the same target.
5. Lay down the files per the placement rules: the system package's
   files go into the **first partition** (in v1), the kernel at its
   root — or, for a kernel given directly, the kernel file. The
   carried records — the specifications and the metadata files (§5.1) — are not placed:
   the Builder does nothing with them except carry them forward.
6. Write the image package's `package-specification.txt` (§8.6), recording the build as built.
7. Emit the artifact as a zip package (§4.4), or as the loose final
   image — the §4.4 exception for Stage 3. The package form carries
   the records forward with it (§5.1): the earlier specifications
   under their numbered names, and the metadata files.

### 8.1 Dependency sources

The Image Builder gets the **system package**. What it needs from
that package it reads from the package's `package-specification.txt`. It
also accepts a **kernel package**: what it needs from that package
it reads from the package's `package-specification.txt`, the same
**`kernel=`** and **`platform=`** keys in that specification's format
(§6.1). The kernel file itself, given directly instead of a
package, is the other input; the rows below cover all three.

| # | Dependency | Sources, in order | If no source answers |
|---|---|---|---|
| 1 | Kernel file (which file is the kernel) | 1. The system package: the **`kernel=`** name/value in its `package-specification.txt` names the kernel file. 2. The kernel package: the **`kernel=`** name/value in its `package-specification.txt` names the kernel file. 3. The kernel file given directly: that file is the kernel | — |
| 2 | Platform (x86 / x64 / arm32 / arm64 / riscv64) | 1. The system package: the **`platform=`** name/value in its `package-specification.txt`. 2. The kernel package: the **`platform=`** name/value in its `package-specification.txt`. 3. The kernel file itself: the kernel is an ELF file, and its header's machine field determines the platform — `EM_386` is x86, `EM_X86_64` is x64, `EM_ARM` is arm32, `EM_AARCH64` is arm64, `EM_RISCV` is riscv64 | Fail — incomplete: the kernel does not identify its platform |

The platform is determined from the kernel — a package's
specification, or the kernel file itself. It is never taken from the
command line: a `-platform` value (§7.2) that disagrees with the
determined platform produces a warning, and the run proceeds with
the determined platform. The disagreement never fails the run.

Composer also reads optional `generation=` and `buildid=` values from the
kernel's ELF notes, including the file named by `kernel=` inside a package.
The generation names Core2, SandyBridge, and Haswell map to `base`,
`sandybridge`, and `modern`; the build ID is lowercase hexadecimal. A package
specification pair is used only when its corresponding kernel note is absent.
When both disagree, the note wins with a warning. A missing note and pair,
an unrecognized generation, or a MOSA note version newer than 1 produces no
generation value and no error. Missing build IDs likewise produce no pair.
Resolved values travel into system and image package specifications; component
and image specifications do not override them.

The kernel file always goes to the **root of the first partition's
filesystem** (in v1 the first partition is the boot partition). The
Builder places it **as-is** — it checks nothing about the binary —
and generates a `file {kernel filename}` command for it in the
image package's specification (§8.6). This holds for every input form: the Builder
uses the **`kernel=`** entry, from whichever specification supplied it,
and creates that command. In v2 the kernel's placement becomes
more dynamic — it may be placed elsewhere than the root; how that
will be specified is to be decided.

#### 8.1.a Defaults

Dependencies that can be determined when they are not specified:

- **Boot sector:** GPT — unless the platform is x86, then MBR.
- **Boot sector code:** if `bootcode` is not specified, the boot
  code area of the boot sector is **all zeros** — the partition table
  and the boot signature (0x55AA) are still written. Without boot
  code, an MBR image does not boot under BIOS until boot code is
  supplied, for example by the Lab's injection (§8.5).
- **Image size:** auto — sized to fit the partitions and their
  overhead; in the default specification (§8) the partition carries
  the headroom (**`size=+5M`**).
- **Label:** `mosa`.
- **Filesystem:** one partition, bootable, FAT32.

### 8.2 The image specification — format

**Example** — a complete image specification in this format
(`bootcode` left blank, the common case):

```text
disktype=gpt
platform=x64
disksize=+64M
bootcode=

partition-name-0=boot
partition-size-0=128M
partition-filesystem-0=fat32
partition-label-0=mosa
partition-bootable-0=true

partition-name-1=data
partition-size-1=1M
partition-filesystem-1=fat32
partition-label-1=data

select 0
file KERNEL.BIN
file BOOTX64.EFI EFI\BOOT\BOOTX64.EFI

select 1
file TEST.TXT
```

#### Image settings

The specification is read **top to bottom**. Tabs and spaces at the
beginning of any line are ignored (trimmed), so lines may be indented
for readability without changing their meaning.

It opens with the image itself, then its partitions.
Everything up to the file layout commands (below) is a **name=value
pair**, one per line:

- **`disktype={mbr|gpt}`** — the disk type: MBR or GPT.
- **`platform={platform}`** — the platform the image is built for (for
  example `x86`, `x64`). It is a check, not a source: when it
  disagrees with the resolved platform (§8.1), the build fails.
- **`disksize={size}`** — total image size. A size is
  fixed (**`disksize=512M`**), `auto`, or `+amount` (**`disksize=+1GB`**).
  `auto` — and an omitted size — means the builder calculates the size
  so everything just fits; `+amount` means auto plus that much
  headroom. A size value is a number with an optional suffix — `B`,
  `K`, `M`, `G` (`KB`, `MB`, `GB` mean the same) — and all units are
  binary: 1K is 1024 bytes, 1M is 1024K, and so on. Partition sizes
  (**`size=`**, below) use the same values.
- **`bootcode={file}`** — points to the file the boot code is taken
  from. It may be left blank; the rules for that case are in §8.1.a.
- **Partitions are numbered, and the number is the identity.** A
  partition's settings are flat name=value pairs of the form
  **`partition-{property}-{index}`**: at most **4** partitions are
  ever supported (indices 0–3), the indices present start at 0 and
  are contiguous (a gap, or an index above 3, is malformed), and the
  number of partitions is the highest index present plus one.
  Partition **0** is the first partition — the one the kernel and
  the components' files go into, and the boot partition. The
  properties are: **`partition-name-{index}`** (a descriptive name —
  on GPT it becomes the partition's name in the partition table; it
  identifies nothing, and commands never use it),
  **`partition-size-{index}={bytes|suffix|rest}`** (`rest` = all
  remaining space; allowed only on the highest index),
  **`partition-offset-{index}=`** (optional; default is the next
  free offset, 1 MiB-aligned), **`partition-type-{index}=`** (a
  friendly name — `fat` — or a raw GPT GUID / MBR hex type byte),
  **`partition-filesystem-{index}={fat12|fat16|fat32|none|swap}`**,
  **`partition-label-{index}={text}`**,
  **`partition-bootable-{index}={true|false}`** (MBR active flag /
  GPT legacy-boot attribute), and
  **`partition-image-{index}={file}`** (fill the partition from a
  prebuilt image instead of composing it from `file` commands).
  Partition sizes follow the same scheme as the image size: fixed,
  `auto`/omitted (fits the content), or `+amount` (content plus
  headroom); `rest` absorbs whatever an explicitly sized image
  leaves. A `swap` partition is reserved space with no file system
  to compose — no `file` / `mkdir` / `attribute` commands apply
  inside it. A FAT32 volume has a minimum size (65,525 clusters):
  when a partition's filesystem is `fat32`, the Builder **silently
  implements that minimum** — a smaller size, fixed or computed, is
  raised to it, regardless of the size given — and the
  image package's specification records the size as built. A volume label is at
  most 11 characters (the FAT limit): a longer
  **`partition-label-{index}=`** is **silently truncated** to that
  length, on MBR and GPT alike. On GPT there is no boot partition
  as such: the UEFI firmware decides what it will boot, so the
  specification designates none — `partition-bootable-{index}=true`
  on GPT sets only the legacy-boot attribute. The Builder never
  writes the firmware's boot entries: those belong to the machine,
  not the image. **In v1 the Builder builds one partition** —
  partition 0: a specification that defines more than one partition,
  or places a file in another partition, fails.

#### File layout

The file layout commands go into the currently **selected**
partition. The layout is line-oriented: verb-first commands, one per
line:

- `select {index}` defines where the file commands that follow it
  go; the layout starts out selecting partition 0.
- `mkdir {path}` creates a folder.
- `file [{index}] {source} {target}` places a file: the bracketed
  index, when present, names the partition the file goes into,
  regardless of the current `select`; without it, the file goes into
  the selected partition. The source is where its
  contents come from, the target is where it lands in the partition.
  **The source is a file inside the input package** (the system
  package, or the kernel package) — as in every `file` command in
  this specification, the source is within the zip file; file commands
  never read loose files from the host. When the input is the kernel
  file alone, that file is the only source.
  The parameters are **space- or tab-separated**; if a parameter
  contains spaces and the line is space-separated, that parameter
  must be **quoted**. The second parameter is optional: when it is
  not specified, the target is the same relative location and
  filename as the source (`file test.txt` takes `test.txt` and
  places it at `test.txt`). **Wildcards are allowed
  only in the source** — the source may name a pattern of
  files; the target may not contain wildcards. When the source is a
  pattern, the target names a folder, and each matched file lands
  in it under its own name. A pattern that matches nothing is
  **silently skipped** — nothing is placed, and it is not an error.
  Target paths are always relative
  to the partition's root — no leading `\`. `file` **auto-creates its
  parent folders**, so `mkdir` is needed only for empty folders and
  for setting attributes on a folder itself.
- `attribute read-only {path}\{filename}` sets attributes as its own
  command; the attribute vocabulary is the FAT set — read-only, hidden,
  system, archive.
- Commands apply in order; later commands win, so an appended pass can
  override an earlier one. Package fragments are inlined in order (one
  level — packages do not nest). Stage 3's optional optimization
  (§8, step 4) resolves those overwrites before anything is written,
  so an overwritten target is written only once.

### 8.3 The build manifest form

The Lab's build manifest is the earlier text description of the same
information the image specification carries; it stands
here as the starting point for the Composer's specification
formats. Its format is the format of §8.2 — the same name=value
settings and the same `select` / `file` / `mkdir` / `attribute`
commands, as in the example at the head of §8.2.

Format notes only: blank lines are ignored, a trailing `#` comment belongs to its line's item (§3.1), and names are case-insensitive. **It is not all name=value** — the settings are
`name=value` pairs, but the file layout (`select`, `file`) is commands,
not pairs. Which names are required and what defaults apply are rules,
and they are this specification's, not brought over with the format.

### 8.4 The component specification format

The component specification (`package-specification.txt`) lives
inside a component package, at its package root. It has the same
format as the build manifest (§8.3) — name=value lines plus
layout commands — except the only commands are `file`, `mkdir`, and
`attribute`:

- `file {source} {target}` — a file to include; repeats, one per
  file. The first parameter is the file's source in the component
  package; the second, optional, is its target location in the
  system — when omitted, the target is the same relative location
  and filename as the source.
- `mkdir {path}` — a folder to create.
- `attribute read-only {filename}` — sets an attribute on a file; the
  attribute vocabulary is the FAT set (read-only, hidden, system,
  archive).

Where two entries name the same target, the later one wins.

The only name=value pairs, at this time, are **`disktype=`**,
**`disksize=`**, and **`bootcode=`**. They **override the image specification**: Stage 3, the Image Builder, uses these values
instead of the specification's. This is how a component that builds
the bootloader supplies the boot sector settings — for example when
the Lab is not used and no injection (§8.5) provides them.

**Example:**

```text
disktype=gpt
bootcode=boot.bin

file boot.bin
file loader.bin
mkdir extras
file extras\resource.bin
attribute read-only extras\resource.bin
```

In v1 a component's files go into the image's first partition,
partition 0. A `file` command may name the partition its file goes
into, by number: `file [{index}] {source} {target}` (§8.2). A
`file` command with no bracketed index places its file in the
selected partition — partition 0, unless a `select` names another.

### 8.5 The Lab's injection

The Image Builder stands alone: it runs from the specification and
the packages alone, with no bootloader and no knowledge of any
environment.

When the Lab runs the Image Builder, the Lab is aware of the
environment — the device the image is being built for, that device's
firmware, and which bootloader that environment requires. From that
awareness, the Lab **injects** its own contribution into the build:

- a dynamic `file` / `mkdir` / `attribute` list, in the build manifest
  form (§8.3), generated for that environment;
- the files themselves: the boot program, the associated
  bootloader files, and the bootcode file (or binary).

The Lab's entries come **last**. They overwrite any name/value pairs
set earlier, and where a Lab file lands where an earlier file
already is, **the last file rules** — the Lab's file replaces it.
The image package's `package-specification.txt` (§8.6) reflects the build after injection.

The injected material, in detail:

- **PXE boot program** — embedded in the Composer library (which
  the Lab hosts) and served from memory: UEFI `BOOTX64.EFI` or
  `BOOTAA64.EFI`; BIOS
  `limine-bios-pxe.bin`. Which one a device gets is decided by that
  device's firmware. The Lab's PXE/TFTP presents each device with a
  **virtual folder** — the boot program, the kernel, and the
  Lab-generated configuration, assembled for that device — not a
  physical staging folder. This supersedes `MOSA-Boot-Spec.md`
  §11 description of the boot program as a file to be placed in a
  `pxe` folder.
- **PXE network services** — the Lab's own environment: the device's
  PXE ROM (2.1 or better), ProxyDHCP answering alongside the router's
  DHCP, and TFTP serving the files. Not a build dependency.
- **Connect-back values** — the Lab's own IP address and port, and
  the token it issues for the run, written into the `limine.conf` it
  generates for the device's virtual folder, and into the image's
  configuration when the Lab builds the image itself. If only a
  finished image file is provided, the Lab may read the image's
  partition and rewrite the configuration file inside it — the one
  exception to §9's rule that the Lab does not modify the image.
  The rewrite happens after image creation, so it is outside this
  specification's scope, and the image package's specification is not updated for
  it.
- **Boot paths** — QEMU boots consume the Stage 3 disk image; PXE
  boots consume the contents of the device's virtual folder (boot
  program, kernel file, and the Lab-generated configuration), not
  the disk image.
- **Framebuffer resolution** — it depends on the target. On real
  hardware the size of the framebuffer is not known in advance, so
  no resolution is specified — the highest resolution available is
  what is wanted, and the bootloader supplies it. For a QEMU virtual
  machine the resolution can be specified, and in the Lab it is
  specified up front; for now, the default is **80% of the screen
  resolution of the machine serving the Lab service** — a
  visibility/usefulness choice for the person watching the run, not
  a kernel requirement. Specifying a resolution is optional in all
  cases.

### 8.6 The image package's package-specification.txt

Written by the Image Builder. Its format is the image specification's format (§8.2) — the same name=value settings and the
same `select` / `file` / `mkdir` / `attribute` commands — except that it
records the build as built: **all** the files, folders, and
attributes placed in the image, and the **final** name/value pairs —
after the defaults (§8.1.a) and after any Lab injection (§8.5). Where
the specification states what is wanted, this specification states what
was done.

Two of the pairs name the build's own files. **`kernel=`** names the
kernel file placed in the first partition — the name the system
package's specification (§7.1) carries. When the artifact is emitted as a package
(§4.4), **`image=`** names the image file within that package, so a
consumer opening the package can locate the image among the
package's files.

**Example:**

```text
kernel=KERNEL.BIN
disktype=gpt
platform=x64
disksize=200M
bootcode=

partition-name-0=boot
partition-size-0=128M
partition-filesystem-0=fat32
partition-label-0=mosa
partition-bootable-0=true

select 0
file KERNEL.BIN
file BOOTX64.EFI EFI\BOOT\BOOTX64.EFI
```

### 8.7 Command line

The tool is **Mosa.Tool.Composer** (§7.2). This stage's
parameters:

- `-image {name}` — the image to build, and its name. Its presence
  runs the build through this stage; without it, no image file is
  built (§7.2).
- `-specification {filename}` — the image specification file (§8).
- `-platform {platform}` — an advisory platform (§7.2). The
  platform is determined from the kernel (§8.1); the build fails
  at this stage only if it cannot be determined at all.
- With `-o {package.zip}` (§7.2), the package contains the image
  under its `-image` name, the image package's specification, and the metadata
  record set (§5.1); with `-image` and no `-o`, the loose final
  image is written under the `-image` name.

## 9. Stage 4 — Lab Pipeline

**Inputs:** an image file (loose, or inside an image package — the package is
located by the package root rule, §4.2, and the image file within it by the
image package's specification's **`image=`** line, §8.6), a device selection, and a checks file.

**Process:**
1. Register the image (one current image per device, per the Lab design).
2. Serve the boot to the device by its boot path (§8.5): image boots
   (QEMU, written media) consume the image; PXE boots consume the
   device's virtual folder — boot program, kernel, and the Lab's
   configuration. For an image input, the kernel served is the file
   named by the specification's **`kernel=`** line (§8.6), taken from
   the image's first partition.
3. Boot the device.
4. Capture the serial output.
5. Run the checks file against the captured log.
6. Report pass/fail and archive the run (log, result, and the image's
   specifications when the image arrived as a package).

The Lab does not modify the image or its specifications — with the single
exception of the connect-back caveat (§8.5): when only a finished image
file is provided, the Lab may read the image's partition and rewrite the
boot configuration file inside it to add its connect-back values.

## 10. The Lab shortcut

The Lab shortcut starts from a **kernel image** — a kernel package, or just
the loose kernel binary — and creates an image directly, without Stages 2–3
being run as separate steps. It can **optionally accept a system package**
as well:

1. If a system package is provided, the shortcut uses it as the Stage 2
   output.
2. If none is provided, the shortcut applies the **same defaults and
   behavior as the System Builder's kernel-only case** (§7.1, §7): the
   system package is just the kernel, with a `package-specification.txt`
   carrying forward what the kernel-only case carries, including any
   generation and build ID determined from a loose kernel. The Lab has no
   separate system defaults of its own.
3. From there the shortcut goes through the Image Builder stage — the same
   pattern again: the image is built by Stage 3's defaults and behavior
   (§8), not by a Lab-specific substitute — and feeds its own Stage 4.
   When the Lab runs the Image Builder, §8.5 applies: it injects its
   own files from its awareness of the environment.

The Lab accepts the kernel image with the `-image` option. The
platform is determined from the kernel, as at every other stage
(§8.1); a `-platform` option may be given and is advisory in the
same way — a disagreement warns, and the kernel's platform is
used.

The shortcut exists for fast iteration. Its output is an ordinary image by
the Stage 3 rules — the same artifact the full chain would produce for
the same inputs — so a result obtained through the shortcut is comparable
to one obtained through the full chain.

## 11. Rules

1. Artifacts move between stages as zip packages or as the stage's loose
   file(s), in the delivery forms of §4.4 — never in an ad-hoc form a
   consumer must guess at.
2. A package's specification is found by the package root rule (§4.2); a package
   whose specification cannot be found that way is malformed, and the failure
   names the file that was looked for.
3. Specifications travel forward unchanged (§5.1, rules 3 and 5).
4. `kernel` and `platform` in the kernel package's
   `package-specification.txt` are required; a kernel
   package without them is malformed. Later specifications repeat them from the
   kernel package's specification rather than restating them independently — with one
   exception: the System Builder may rename the kernel file (§7.1), and
   from Stage 2 on, the system package's specification's **`kernel=`** line is the
   authoritative name.
5. A stage's specification records only inputs actually consumed and outputs
   actually produced (§5.1, rule 4).
6. Baked-in kernel boot options are inputs to Stage 1 only; no later stage
   can add to or override them.
7. The Lab does not modify the image or its specifications (§9) — the single
   exception is the connect-back configuration-rewrite caveat (§8.5).
8. An image built by the Lab shortcut is a Stage 3 artifact under Stage 3
   rules (§10); the shortcut changes who runs the steps, not what they are.
9. Stage 2 inclusion is governed by each component package's own
    `package-specification.txt` (§3, §7): in v1 every file a component
    package's specification identifies is included — there are no
    optional components in v1 (deferred to v2).
10. A loose kernel file given to the System Builder with no kernel package
    is the whole kernel input (§7): the Builder assumes it is the only
    kernel file and places it at the root of the system package, as-is.
11. If no component packages are provided, the system package is
    kernel-only: its `package-specification.txt` carries forward the
    kernel, the platform, any determined generation and build ID, and the
    kernel specification's file entries. For a loose kernel, the metadata is
    determined from the kernel file (§8.1).
12. The Lab shortcut (§10) starts from a kernel image and optionally accepts
    a system package. With no system package, it uses the System Builder's
    kernel-only defaults and behavior — the Lab defines no defaults of its
    own; the defaults live in the stages it stands in for.
13. The Image Builder (§8) takes a kernel, or a system package (which
    includes the kernel), plus an image specification when
    one is provided. Its minimum dependency set is the kernel image and
    the platform (§8.1); everything else, if not provided, can be
    defaulted (§8.1.a).

## 12. Verification

- **Package checks (host tests):** the package root rule against zips with
  the specification at the root, single-subfolder-wrapped, and malformed; specification parse and
  required-field checks; travel-forward checks (a system package contains
  the kernel package's specification byte-identical to the one the compiler wrote,
  under its numbered name).
- **Stage checks:** Stage 2 fails on a component package whose
  `package-specification.txt` names a file the package does not
  contain. Further checks:
  - Stage 2, kernel-only: a kernel package with no component
    packages produces a system specification carrying **`kernel=`**,
    **`platform=`**, optional kernel generation and build ID, and the kernel's
    file entries; a loose kernel produces **`kernel=`**, **`platform=`**, and
    any generation and build ID found in the file.
  - ELF metadata: test all supported generations and aliases, build IDs,
    package fallbacks and disagreement warnings, and newer MOSA note versions.
  - Stage 3 platform resolution: a build fails when the platform
    cannot be determined (a package whose specification lacks
    **`platform=`**; a kernel file whose ELF header names no known
    platform), and when the image specification's **`platform=`**
    disagrees with the determined platform; a `-platform` that
    disagrees with the determined platform produces a warning, and
    the build proceeds.
  - Two components naming the same target: the later entry wins,
    and with the optimization (§8 step 4) the target is written
    exactly once.
  - Override precedence (§8 step 1): the defaults apply only where
    nothing sets a value; component pairs override the image
    specification; the Lab's injection overrides both.
  - A `fat32` partition smaller than the FAT32 minimum comes out at
    the minimum size, silently, with the size as built recorded in
    the image package's specification; a **`label=`** longer than 11 characters is
    silently truncated.
- **End to end:** a kernel built, packaged, composed into a system, imaged,
  and run in the Lab produces a run archive whose specifications match the
  packages produced at each stage; the same kernel through the Lab shortcut
  produces an equivalent image and a comparable run.

## 13. Open questions

None.

