Developer validation
=====================

This guide covers internal validation scripts. Run commands from the repository
root unless noted. Most scripts require PowerShell or Python, the .NET SDK, and
QEMU. Use a dedicated ``-OutputRoot`` for concurrent or isolated runs. A QEMU
pass establishes only the behavior exercised by that test configuration; it
does not establish physical-hardware safety or general correctness.

Compiler and unit-test checks
-----------------------------

``QuickValidation.ps1`` builds the required projects, compiles one x86 method,
and runs its tests in QEMU. By default it checks ``CallOrderI4I4_2`` at
optimization level 0:

.. code-block:: powershell

   ./Diagnostics/DeveloperValidation/QuickValidation.ps1

Use ``-CompileFilter 'Type::Method'``, ``-TestFilter 'Type.Method'`` and
``-Optimization 0`` through ``9`` to select another method and level. Use
``-CompileOnly`` to skip QEMU execution; ``-Platforms x86,x64,ARM32`` adds
compile-only targets while execution remains x86. These cross-architecture
checks compile methods but do not execute them. A filter selects execution
tests, not full-image compilation, and an unmatched filter fails. Use a unique
output root to isolate .NET and MOSA artifacts:

.. code-block:: powershell

   ./Diagnostics/DeveloperValidation/QuickValidation.ps1 -OutputRoot C:\mosa-validation

For a direct compile-only method check, build ``Mosa.Tool.Compiler`` and a
bootable entry assembly, then run the CLI with ``-compile-filter``. For example::

   dotnet bin/Mosa.Tool.Compiler.dll bin/Mosa.BareMetal.TestWorld.ARM32.dll -arm32 -o0 -check -compile-filter 'CallOrderTests::CallOrderI4I4_2'

This compiles matching methods individually; it does not link an image, compile
dependencies as a test, or execute code. The entry assembly must have a valid
startup method and its runtime and plug assemblies must be available.

``DirectIRValidation.ps1`` builds sample test stages and checks successful
execution, observable behavioral failures, invalid stage and selection errors,
and parameter promotion and address-taken fallback in x86 QEMU. The promotion
checks use optimization level 3 regardless of the script's ``-Optimization``
setting. Use ``-OutputRoot`` to isolate build and runtime outputs. The runner can
also inject a test-defined ``DirectIRTestStage`` after CIL decoding; select exactly
one unit-test method with ``-ir-stage``. Override ``AfterParameterPromotion`` to
return ``true`` when inspecting the result of the IR parameter-promotion stage.
With basic optimizations disabled, the test stage still runs after decoding.
A stage must report at least one replacement, and the test author must ensure
that the rewritten instructions have the intended types and semantics.
``QuickValidation.ps1`` accepts ``-IRStageAssembly`` and ``-IRStageType`` together
for its execution step; compile-only checks do not use the stage.

``ARM64ExtendedParameterValidation.ps1 -OutputRoot C:\mosa-arm64-validation``
forces signed and unsigned 8-, 16-, and 32-bit parameter loads into IR and runs
boundary cases under ARM64 QEMU at ``-o0`` and ``-oMax``. It deliberately
changes the unused upper bytes of each parameter slot before the tested load,
and checks that a full-width load produces failures. The script requires an
isolated output root and does not run fuzzy tests.

``ARM64WorkerRecoveryValidation.ps1 -OutputRoot C:\mosa-arm64-recovery``
runs the standard ARM64 suite as a baseline, terminates one of its own two
QEMU workers during a second run, and checks restart and matching test totals.
It requires Windows, a dedicated output root, and at least two processors.

``ARM64BootProbe.ps1 -OutputRoot C:\mosa-arm64-boot`` checks Limine boot,
managed execution, and return from the four scheduler SVCs while the scheduler
is inactive. Use ``-Optimization 0`` through ``9``. It does not initialize the
full kernel or test scheduling, context switching, or timer preemption. The
ARM64 exception context does not currently preserve floating-point/SIMD state,
so interrupt and scheduler safety for that state remains unresolved. Completing
this requires saving and restoring all 128 bits of V0-V31, FPCR, and FPSR across
exception entry and thread switches, initializing new thread state, and testing
both cooperative switches and timer preemption on each processor. An attempted
expanded exception frame reached the SVC checks but faulted during the four-core
scheduler probe with an instruction abort at address zero; it was removed. The
cause remains unverified, so the existing frame must not be assumed safe to
extend without a regression probe.

``ARM64SchedulerProbe.ps1 -OutputRoot C:\mosa-arm64-scheduler`` starts four
QEMU ARM64 CPUs and checks a worker pinned to each CPU, cooperative yields,
and at least two timer ticks on each processor. Use ``-Optimization 0`` through
``9``. This is an experimental probe, not full-kernel, physical-hardware,
multicore-GC, or floating-point/SIMD context-preservation validation.

``ParameterPromotionStage`` runs after CIL decoding and before other IR
optimizations and SSA. It examines IR parameter uses, not CIL opcodes. Assigned
full-width integer parameters are eligible only when every use is a matching
parameter load or store. Address-taking, mixed-width or other accesses, split
parameters, protected regions and multiple entry points prevent promotion.
Eligible loads and stores become moves to a virtual register. Its initial load is
placed before the first use in the nearest common dominator, outside cycles so
backedges cannot reload the original stack value. A separate entry block is used
when the original start block is cyclic.
``ParameterPromotionStageTests`` in ``Mosa.Compiler.Framework.xUnit`` also
exercise synthetic IR without a CIL method body, including safety gates and
repeated execution.

The validation scripts ``IDEValidation.ps1``,
``ParallelUnitTestValidation.ps1``, ``QemuCleanupValidation.ps1`` and
``ARM32UnitTestValidation.ps1`` exercise disposable QEMU images. The IDE check
covers all four IDE positions, persistence and bounds, sparse-disk access across
the 28- and 32-bit LBA boundaries, and modern VirtIO block reads, writes,
multi-request transfers and read-only handling. It creates its own images and
does not accept an existing disk. The other scripts check parallel-run result
parity and crash recovery, QEMU child-process cleanup, and selected ARM32
host-driven cases plus full-image compilation. ARM32 execution remains
experimental.

``ParallelPlatformValidation.ps1`` builds isolated outputs and verifies two
workers, diagnostic progress and test results on x86, x64 and ARM32. Set
``-OutputRoot`` to keep concurrent runs separate.

``ARM32QuickUnitTests.ps1`` runs a smaller, opt-in selection of ARM32 call,
integer, floating-point, gradient, and wallpaper regression tests at ``-o0``
by default. The wallpaper smoke renders 32 by 18 pixels; the original
full-size tests and unfiltered suite are unchanged. This selection is not a
substitute for the complete suite. Run it from the repository root with::

   ./Diagnostics/DeveloperValidation/ARM32QuickUnitTests.ps1

Use ``-Optimization 0`` through ``9`` and a dedicated ``-OutputRoot`` for
image and log files. The script builds into the shared ``bin`` directory;
avoid running it concurrently with other builds or test runs using that output.
Each selected group compiles a full image and is reported separately.

Outstanding ARM32 validation: complete the full unfiltered ``-o0`` suite and
investigate its runtime and progress reporting. A prior 640-by-480 wallpaper
render took approximately 17 minutes on QEMU ARM32; a later full run was
stopped before reporting a result. The quick selection does not establish that
the full suite passes. Preserve the existing full-size test when addressing
its runtime.

Nova and desktop checks
-----------------------

* ``ARM32SecondaryProcessorProbe.ps1 -OutputRoot C:\mosa-arm32-smp`` builds
  isolated ARM32 Nova images and checks both disabled startup and four-core
  mailbox acknowledgements on QEMU's Raspberry Pi 2. Secondary processors
  remain parked; this does not validate managed SMP or physical hardware.
* ``ARM32NovaPreview.ps1 -OutputRoot C:\mosa-arm32-nova`` builds isolated
  outputs, boots the opt-in ARM32 preview and checks its first frame and QEMU
  framebuffer. Set ``-Optimization`` to select the optimization level. This
  does not test keyboard, mouse, scheduler threads, or physical hardware.
* ``CaptureNovaDesktop.py`` manually refreshes the shared 1280x720 x86 desktop
  screenshot in ``Source/Docs/images/nova-desktop.png``. Review the image
  before committing it; this is not an automatic visual regression test. Run
  ``python Diagnostics/DeveloperValidation/CaptureNovaDesktop.py`` from the
  repository root; the script uses bundled Windows QEMU or ``qemu-system-i386``
  on PATH and accepts ``--qemu`` to select another executable.
* ``RenamedEntryBoot.py`` boots renamed x86, x64 UEFI, and ARM32 Nova assemblies
  and checks their entry symbols. The x64 check exercises Limine startup.
* ``X64NovaDesktopSmoke.py`` checks x64 UEFI desktop rendering and input, and
  requires ``##PASS##`` to follow the first presented frame. With
  ``--processors 4`` it additionally requires per-processor scheduler work,
  timer preemption, and concurrent page-remapping checks before the host reports
  success. It uses repository Windows QEMU and firmware; it does not establish
  general SMP, GC, or physical hardware safety. A previous black framebuffer
  was traced to standard VGA being disabled after an invalid IRQ registration;
  the check now requires that VGA initialize and verifies visible desktop text.
  ``--startup-only`` runs just those initial checks. A subsequent guest page
  fault while awaiting the PCI report remains unresolved. Add ``--virtio
  --startup-only`` to check the x64 VirtIO path instead; ``--resize`` uses a
  Windows SDL window and verifies two resize presentations, and ``--wallpaper``
  also waits for procedural wallpaper regeneration after each resize.
* ``X86NovaDesktopSmoke.py`` checks x86 desktop layout, keyboard input, disk
  reporting, packaged FAT test-file contents, and marker ordering. It can check
  Multiboot or VirtIO graphics. A recent Multiboot run failed at the mouse
  restore check; the pre-cleanup QMP implementation failed there too. Its cause
  has not been established.
* ``X86NovaWallpaperSmoke.py`` compares the procedural wallpaper framebuffer
  with the host preview, allowing a small channel tolerance for rounding. It
  does not assess visual similarity. Recent 640x480 Multiboot runs at ``-o0``
  and ``-o9`` reached the wallpaper-ready marker but the framebuffer did not
  match the host preview. The pre-cleanup probe, with only its readiness marker
  updated, produced the same mismatch at ``-o9``. Build a 640x480 wallpaper-only
  x86 image with the boot options used by the preview, then run the script with
  the QEMU executable, image, and generated preview PNG.
* ``WindowsConsoleBenchmark`` is a host-side synthetic console benchmark.

The retired legacy desktop scripts also covered window management, startup
progress, procedural wallpaper progress, display errors, bitmap background
pixels, and benchmark output. The current desktop smoke does not replace those
end-to-end checks. Host tests separately cover window management, startup layout,
wallpaper progress, and benchmark logic; they do not prove guest presentation.
The bitmap probe targeted a desktop entry point that Nova no longer calls.

For the x64 desktop, representative Windows QEMU runs are::

   python Diagnostics/DeveloperValidation/X64NovaDesktopSmoke.py --optimization 0
   python Diagnostics/DeveloperValidation/X64NovaDesktopSmoke.py --processors 4 --optimization 0
   python Diagnostics/DeveloperValidation/X64NovaDesktopSmoke.py --optimization 9

For an x86 desktop image, pass the image to
``X86NovaDesktopSmoke.py``; use ``--virtio`` for a VirtIO graphics image.

Use a dedicated output directory when scripts build or boot images. These
smokes cover selected behavior only; they do not establish full desktop
correctness, general SMP or physical-hardware safety. The existing CI demo
jobs run x86; the VMware SVGA job uses the default console mode and does not
validate the graphical desktop or SMP.

Wallpaper regression validation
-------------------------------

Run the linked-source host wallpaper, coverage, and gradient tests with::

   dotnet test Source/Mosa.Kernel.BareMetal.xUnit --filter "FullyQualifiedName~WindowsWallpaperTests|FullyQualifiedName~WindowsCanvasTests|FullyQualifiedName~WindowsLinearGradientTests"

The desktop regression checks the 640-by-480 native sample (``4281087389`` at
``(320, 365)``), opacity, and every visible pixel against a parallel render
with padded stride. Coverage golden tests include fractional self-intersections
with inactive contours and both fill rules.

Host timings do not replace native execution. To validate the original x86
unoptimized desktop test, build the runner and x86 test assembly together, then
run::

   dotnet build Source/Mosa.Utility.UnitTests/Mosa.Utility.UnitTests.csproj
   dotnet build Source/Mosa.UnitTests.BareMetal.x86/Mosa.UnitTests.BareMetal.x86.csproj
   dotnet bin/Mosa.Utility.UnitTests.dll -filter WindowsWallpaperTests.RenderDesktopSize -o0 -check

Keep the native watchdog, test inputs, and expected pixel unchanged. Fix a
rendering timeout in rendering rather than hiding it by extending the runner
timeout.

PVH microvm checks
------------------

``PvhMicrovmValidation.py`` builds the normal, unmodified x86 Starter kernel as
an ELF64/EM_386 PVH image, checks the loaded Xen physical-entry note and segment
layout, and boots it in QEMU ``microvm`` with a modern ``virtio-net-device``.
It requires the normal application pass marker and MMIO version 2/network device
initialization markers, and rejects guest fatal markers. A negative control with
a corrupted note must fail before QEMU starts.

.. code-block:: bash

   python3 Diagnostics/DeveloperValidation/PvhMicrovmValidation.py \
     --qemu /path/to/qemu-system-i386 \
     --firmware /path/to/qemu/firmware \
     --library-path /path/to/qemu/libs \
     --module-dir /path/to/qemu/modules \
     --output /tmp/mosa-pvh-validation

``--library-path`` and ``--module-dir`` are only needed for an isolated QEMU
installation. ``--skip-build`` reuses ``--output/starter-pvh.bin`` and therefore
requires that file to exist in the selected output directory. ``--two-devices``
attaches two network transports in adjacent MMIO slots and requires two identity
reads and two network initialization markers. The firmware directory must contain
``qboot.rom``, ``multiboot.bin``, ``multiboot_dma.bin`` and ``kvmvapic.bin``.

This is a one-vCPU x86 PVH and MMIO initialization test. It does **not** validate
packet I/O, DHCP/networking, interrupt routing, timers, SMP, x64 long mode,
Firecracker, Dragonball, or physical hardware. A separate negative control appends
``virtio_mmio.device=4K@0x05000000:5`` to place an inventory entry in available RAM;
it must report a device-range authorization failure, produce no network
initialization, and still reach the normal application pass marker without a fatal
marker. Firecracker requires a separate KVM-enabled runtime test. Dragonball
``dbs-miniball`` uses the Linux x86 boot protocol for ELF kernels and needs a
separate adapter; a PVH note alone does not make an image compatible with it.

Networking and benchmark checks
-------------------------------

``X86NovaNetworkSmoke.py`` checks the opt-in x86 Nova network probe. The
``both`` selection tests e1000 and modern VirtIO-Net; ``vmxnet3``,
``e1000-slot25`` and ``e1000-function7`` select additional adapter and PCI
enumeration checks. It starts a host UDP echo server
on port 23001 and requires working DNS. The probe exercises DHCP or static
configuration, gateway ping, DNS, and UDP echo; QEMU user networking does not
support host-to-guest ICMP echo. These settings are not wired to ordinary Nova
startup. The VirtIO-Net driver requires QEMU's modern VirtIO PCI device;
legacy/transitional devices are unsupported.

``RunBenchmarks.ps1`` builds an isolated benchmark image, boots QEMU three
times per requested optimization level, and checks 25 samples per boot. It
writes serial logs, ``samples.csv`` and ``summary.csv`` under the gitignored
``artifacts/benchmarks`` directory. Use ``-OutputRoot`` to isolate another run
and ``-QemuPath`` if automatic QEMU discovery fails. ``-Boots 1`` is a quick
correctness smoke run; optimization levels 0 through 9 are accepted. It does
not overwrite the normal TestWorld binary in ``bin``. Measurements are
emulated timings, not native hardware performance results.

Secondary-processor experiments
-------------------------------

The startup and scheduler scripts are experiments, not production SMP
acceptance tests. Host xUnit tests exercise candidate selection, Multiboot
parsing, APIC attachment, allocation-policy decisions, scheduler dispatch
ownership, trampoline selection, startup PTE verification, and register
behavior using synthetic memory or host threads. They do not prove complete
physical-memory ownership, firmware routing, hardware IPI delivery, processor
startup, or memory ordering.

``SecondaryProcessorGateValidation.ps1`` boots x86 TestWorld in QEMU to check
default-off and Limine-scoped opt-in startup, parked acknowledgements, candidate
reservations and mappings, and rejection when bootstrap-stack sentinel words
cross the highest candidate page. ``PitTimerValidation.ps1`` compares the PM
timer helper's 10 ms, 200 microsecond, and 50 ms intervals with PIT channel 0,
checks invalid intervals, and then boots TestWorld.

``SecondaryProcessorStartupProbe.ps1`` builds isolated test-only kernel
variants to exercise startup failures, missing processors, invalid stacks and
mappings, NMI handling, identity-map retries, conflicting mappings, protected
frame releases, and boot-processor scheduling after an eight-CPU startup. Some
variants inject failure state or perform raw APIC writes; they do not validate
all physical hardware or the complete GC and interrupt contracts.

``MulticoreLockStress.ps1`` checks selected locking, interrupt-state,
allocation, mapping, thread, wakeup, monitor, and floating-point/SIMD behavior
on QEMU processors. Its worker count must match the requested QEMU CPU count.
``-ExperimentalScheduler`` enables test-only scheduler behavior. These runs do
not establish general device or GC safety and must not be interpreted as
production SMP acceptance. The direct x86 TestWorld boot uses the launcher with
``-cores`` and ``secondary-processors=1``; the serial log should show MADT
discovery, reserved candidates, sequential INIT/SIPI startup, parked
acknowledgements, and TestWorld completion. A missing log line may indicate
startup declined the configuration or validation stopped before IPI delivery.

``Diagnostics/X86SecondaryProcessorProbe`` runs preassembled test trampolines
on QEMU secondary processors with disposable handoffs and page tables. Injected
register values model unsupported features; they are not tests of those actual
hardware configurations. These are not MOSA kernel boots and do not establish
the kernel's ownership, interrupt-routing, NMI-safety, or resource-lifetime
requirements.

See ``../X64UefiBoot/README.rst`` for x64 UEFI diagnostic boot options and
probe limitations.
