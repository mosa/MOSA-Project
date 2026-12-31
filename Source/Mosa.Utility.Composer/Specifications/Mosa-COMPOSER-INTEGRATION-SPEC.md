# MOSA Composer — Integration Specification

Companion to the Composer Specification
(`Mosa-COMPOSER-SPEC.md`), which defines the contract, and the
Implementation Design (`Mosa-COMPOSER-IMPLEMENTATION-SPEC.md`),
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
  The Lab is not modified by this integration. It will consume the
  Composer library when the stages are wired together; its shortcut
  (§10 of the Composer specification) is a later step.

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

- **T1 — Platform from the kernel filename.** For a loose kernel
  file, the platform is taken from the filename (`x86`, `x64`,
  `arm32`, `arm64` appearing in the name), because the compiler
  does not yet emit a kernel manifest to read it from. *Retires
  when:* the compiler emits the kernel package with
  `kernel-manifest.txt`; the platform then comes from the manifest,
  or from `-platform` for a loose kernel file, as §8.1 of the
  Composer specification provides.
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
  this build).** The Lab's PXE/TFTP virtual folder presents the
  boot programs from streams embedded in the Lab service, not from
  files on disk. Partly landed: the BIOS boot program
  (`limine-bios-pxe.bin`) is served from its embedded stream; the
  UEFI boot programs (`BOOTX64.EFI`, `BOOTAA64.EFI`) still
  materialize into a folder at first need. *Retires when:* all
  three are served from streams.

## 4. What drives the chain: the runner

A **runner** drives the chain: it runs the stages in
sequence over the one container. The chain can
also be **started with the Compiler Stage from the Lab** — the Lab
starts the same runner at Stage 1, and the output is the same. The
one caveat: when the Lab starts the chain, it injects **its own
handler** into the Image Builder's chain, just before the Image
stage finishes the container — before the image-manifest and the
image file are written (the §8.5 injection, in its chain position).
Nothing in the first build depends on the runner: the stages are
separate tools over one library, and the runner is built on top of
them.
