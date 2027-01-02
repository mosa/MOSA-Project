# MOSA Composer — Integration Specification

Companion to the Composer Specification
(`MOSA-Composer-Spec.md`), which defines the contract, and the
Implementation Design (`MOSA-Composer-Implementation-Spec.md`),
which defines the internal shape of the code. This document covers
how the Composer is integrated into the existing codebase: what
already exists, the first build's scope, and the temporary steps
the first build takes, with what retires each one.

## 1. What already exists

- **Stage 1, the Compiler** — `Mosa.Tool.Compiler` over
  `Mosa.Compiler.Framework`. It emits the kernel binary (and
  optional map and debug files). It writes no `kernel-manifest.txt`
  and no package; integrating it is a later step (see T1).
- **Stage 3 seed** — `Mosa.Utility.BootImage` builds boot images
  for the existing Launcher. It stays as it is; the Composer's
  Image Builder has its own generator (Implementation Design §7.7),
  reusing BootImage's sizing and partition helpers where they fit.
- **Stage 4, the Lab** — `Mosa.Utility.Lab` and `Mosa.Tool.Lab`.
  The Lab hosts the Composer library in-process and drives the
  same runner as the tool (§4); its shortcut (§10 of the Composer
  specification) is the first integration slice (§5).

## 2. First-build scope

Build new; change nothing that already exists, except the solution
files, which gain the new projects.

- New projects: `Mosa.Utility.Composer` (the library, with the
  `Compiler`, `System`, and `Image` sub-namespaces),
  `Mosa.Tool.Composer` (the one tool — the runner as a
  command line), and `Mosa.Utility.Composer.xUnit` (tests). (First
  built as `Mosa.Utility.Pipeline` with two stage tools; rebuilt
  under Composer with the one-container redesign, 2026-12-31.)
- The compiler is not changed. The Lab is not changed.
- Stage 3 builds **one filesystem** (one partition) in the first
  build; the general partition model is v2 work and gets a new
  generator.
- The library works on virtual packages (Implementation Design
  §2). The standalone tools are the zip boundary: they read and
  write the zip packages of the Composer specification. Inside the
  library, the specification-file backing is what the first build
  exercises.

## 3. Temporary integration steps

Each step is a deliberate simplification of the first build. Each
names what replaces it; when the replacement lands, the step and
its code go away.

- **T1 — No kernel package from Stage 1.** The compiler does not
  yet emit a kernel package with `kernel-manifest.txt`, so a loose
  kernel file is the normal Stage 1 output. The platform half of
  this step is already retired: the platform is determined from
  the kernel file itself — the kernel is an ELF file, and its
  header's machine field names the platform (§8.1 of the Composer
  specification).
  *Retires when:* the compiler emits the kernel package with
  `kernel-manifest.txt`; the platform then comes from the
  manifest, as §8.1 provides.
- **T2 — TEST.TXT pseudo action.** The System Builder's default
  handler adds a file `TEST.TXT` at the root, containing exactly
  `This is a test file.`, in **all** builds, with or without
  components. It gives every stage downstream something to carry
  and place while real component content is not flowing yet.
  *Retires when:* real component packages flow through Stage 2.
- **T3 — No `MosaSettings`.** The Composer library takes plain
  values; nothing in it
  reads `MosaSettings`. This decoupling is **permanent**, not a
  simplification. Within the Image Builder's chain, sizes and
  defaults are resolved in the build handler, over the final
  container (Implementation Design §7.7).
- **T4 — PXE files served from streams (Lab-side, external to
  this build).** **Retired.** All three PXE boot programs —
  `limine-bios-pxe.bin`, `BOOTX64.EFI`, and `BOOTAA64.EFI` — are
  embedded in the Composer library and served from memory through the
  PXE/TFTP virtual folder; none is materialized into
  `<home>/pxe/`. (Before this retired, the BIOS program was
  already served from its stream while the UEFI programs were
  emitted into `<home>/pxe/` at first need.)

## 4. What drives the chain: the runner

A **runner** drives the chain: it runs the stages in
sequence over the one container. The chain can
also be **started with the Compiler Stage from the Lab** — the Lab
starts the same runner at Stage 1, and the output is the same. The
one caveat: when the Lab starts the chain, it injects **its own
handler** into the Image Builder's chain, just before the Image
stage finishes the container — before the image-manifest and the
image file are written (the §8.5 injection, in its chain position).
The runner lives in the library: `Mosa.Tool.Composer` is the
runner as a command line, and the Lab (§5) hosts the same runner
in-process, supplying its own inputs, its §8.5 injection handler,
and its output handling.

## 5. The Lab integration

The first integration slice is the Lab shortcut (§10 of the
Composer specification): a kernel in, a booted device out. The
Lab-side behavior is specified in the Lab implementation
specification (§13); this section records how the two codebases
meet.

- **One runner, two hosts.** The Lab hosts `Mosa.Utility.Composer`
  in-process and drives the runner (§4) over one container,
  supplying the input, its §8.5 injection handler for the selected
  device, and the output handling. Composition is per selected
  device, at stage time (`stage`, and `run`, which stages first);
  QEMU virtual devices are not a special case.
- **`image=` for both.** `stage` and `run` keep the one `image=`
  key: the Lab works out the form from the file. A package declares
  itself by the `package-specification.txt` at its root; a loose file is read for a
  partition table — it has one, it is a disk image; it has none, it
  is a kernel.
- **Packages are the stored artifacts.** What a device's folder
  keeps is zip packages. Supplying only a kernel creates a package
  (the runner's system package; no image yet). A package filed
  over a stored one **overwrites** it — packages never merge, and
  nothing marks a package as an update. When a package is
  what a device holds, the Lab creates the image from it at stage
  time: composing through the Composer from a kernel or system
  package, or unpacking an image package (Composer specification
  §9). A command creates a package from a device's image: the
  specification is read back from the image — partition pairs from its
  partition table, `kernel=` from the first partition's root,
  `platform=` from that kernel's ELF header — and is descriptive
  only; no build record is recoverable from a bare image.
- **The Composer is the only engine.** Where there is a kernel
  file, the Composer builds the image — and rebuilds it when the
  kernel is supplied again. The Lab's `file kernel=` files the
  package the same way; its former compose-at-filing behavior is
  replaced. The one exception: when only a finished image was
  provided, the Lab updates the boot configuration within the
  image in place, without the Composer (the connect-back caveat,
  Composer specification §9).
- **The HardwareDebugger goes away.** `Mosa.Tool.HardwareDebugger`
  and `Mosa.Utility.HardwareDebugger` are removed from the repo,
  with their test project (`Mosa.Utility.UnitTests.xUnit`, whose
  tests are the HardwareDebugger's own). The Lab never referenced
  them — its device-facing machinery was copied in at the build
  and is the Lab's own (Lab implementation specification §21.1) —
  so the removal changes nothing in the Lab. The Lab's integration
  surface is the Composer: it is a host of the runner, and nothing
  else stands between it and the devices.
- **Bootloader supply.** The Lab home folder keeps bootloader
  material as packages in `<home>/bootloaders/` — one package per
  platform, identified by the `platform=` in its
  `package-specification.txt`, read at compose time (Lab
  implementation specification §13.6). The §8.5 injection draws
  from the first source that supplies the files: the home
  package for the image's platform, then files the input itself
  carries, then the bootloader files embedded in the Composer
  library (the built-in supply, BIOS bootcode included). Only a
  platform the built-in supply does not cover can still fail at
  the injection point. A PXE device
  needs no on-image bootloader files and composes either way.
  The PXE boot programs stay embedded in the Composer library,
  served from memory (T4, retired).
- **Filing.** A composed image files into the device's `<mac>/image/`
  folder as its current image, under the pristine rule, with the
  Composer record set filed alongside; the composed image's
  `package-specification.txt` takes
  the builder's-manifest slot, and the Lab generates no specification of
  its own for a composed image. A failed compose files the record
  set plus `error.txt` instead of an image, and no boot starts.
  From filing on, the existing machinery runs unchanged: the
  per-run instance copy, the connect-back refresh of `limine.conf`,
  power, serial, checks, verdict.
