###########
Development
###########

*******************
Scheduler priorities
*******************

The bare-metal scheduler exposes ``SchedulerPriority.Low``, ``Medium`` and ``High``. Threads default to Medium; use the priority overloads of ``Scheduler.CreateThread``, ``CreateThreadOnProcessor`` or ``CreateRecyclableThreadOnProcessor`` to set it before a thread becomes runnable. An existing kernel ``Thread.Priority`` can also be changed, and ``ThreadSnapshot.Priority`` reports the observed category. ``Scheduler.ParallelFor`` workers inherit the caller's priority for each invocation. Its optional worker-name overload labels each assigned worker with a one-based instance number; the name remains until that worker is assigned another job.

Internally Low, Medium and High use values 3, 5 and 7 respectively. Each value is the maximum number of timer ticks in a turn; an explicit yield, sleep, termination or idle wait ends the turn early. The scheduler scans runnable threads in round-robin order on each processor, so a lower-priority runnable thread is not skipped by higher-priority threads. A priority change takes effect when the next turn begins. Scheduling remains processor-bound and priorities do not guarantee wall-clock latency or resolve priority inversion on shared locks.

************
Demo testing
************

After a visible Nova desktop change, refresh the shared introduction and demo screenshot. Build the solution, install Python 3 and QEMU, then run from the repository root:

.. code-block:: text

   python Diagnostics/DeveloperValidation/CaptureNovaDesktop.py

The script compiles a fresh x86 image, boots QEMU headlessly and captures the 1280x720 VirtIO desktop with the packaged wallpaper to ``Source/Docs/images/nova-desktop.png``. It waits until CPU Performance Monitor shows a CPU percentage, failing on timeout rather than saving an unavailable reading. It uses the bundled Windows QEMU or ``qemu-system-i386`` on PATH; use ``--qemu <path>`` to select another executable. Review the resulting image before committing it. This is a manual refresh, not an automatic check for visual changes.

Nova's renamed-entry validation below boots its x86, x64 and ARM32 console images in QEMU. It also checks x64 framebuffer output and exercises keyboard input, backspace, help, unknown commands and quit. For compiler validation, run it with both ``--optimization 0`` and ``--optimization 9``.

On Windows, the x64 desktop has a separate QEMU smoke test, run after building the solution::

   python Diagnostics/DeveloperValidation/X64NovaDesktopSmoke.py --optimization 0
   python Diagnostics/DeveloperValidation/X64NovaDesktopSmoke.py --processors 4 --optimization 0
   python Diagnostics/DeveloperValidation/X64NovaDesktopSmoke.py --optimization 9

It compiles a fresh UEFI image, requires the Limine framebuffer and first-frame markers, restores the main terminal using the mouse, and checks rendered ``help``, ``showpci`` and the packaged FAT test-file contents after keyboard input. With multiple processors it also requires per-processor scheduler work, timer preemption and concurrent page-remapping checks. These tests cover only selected behavior and do not establish general SMP, GC or physical-hardware safety. The script uses the repository's Windows QEMU and firmware; ``--timeout`` adjusts the guest timeout and ``--screen`` saves the final screenshot.

For a current-layout x86 desktop check, build an image with ``-autolaunch-off -video -video-width 640 -video-height 480 -bootoptions serialdebug,ui=gui,windowsdisplay=multiboot`` and run::

   python Diagnostics/DeveloperValidation/X86NovaDesktopSmoke.py <image.img>

The check waits for the desktop and wallpaper, restores the terminal, and verifies keyboard input, disk reporting and the packaged FAT test-file contents. For VirtIO graphics, build with ``windowsdisplay=virtio`` instead and append ``--virtio``. It uses the repository's Windows QEMU; ``--timeout`` adjusts the guest timeout and ``--screen`` saves the last framebuffer capture.

For Nova's x86 background, build a disk image with ``-autolaunch-off -vmware-svga -include NovaAssets -bootoptions serialdebug`` from the output directory, then run:

.. code-block:: text

   python Diagnostics/DeveloperValidation/X86NovaBackgroundSmoke.py <qemu-system-i386> <image.img> <bin/NovaAssets/NOVA.BMP>

The test compares every framebuffer pixel with the packaged bitmap. To test missing-image handling, build without ``-include NovaAssets`` and append ``--expect-missing`` to the test command.

The older layout-specific x86 compositor smoke test can be run on images built with ``-autolaunch-off -video -video-width 640 -video-height 480 -bootoptions serialdebug,ui=gui``:

.. code-block:: text

   python Diagnostics/Test-Harness-Tools/DeveloperValidation/X86NovaWindowsSmoke.py <qemu-system-i386> <image.img>

This test assumes an older taskbar and window layout and needs updating for the current desktop; use the current-layout check above for basic validation. It attempts to check taskbar presentation, terminal output and scrollback, opening and closing an overlapping window, and resizing, minimizing, maximizing and restoring the terminal with the mouse; it does not validate all desktop features. To test VirtIO, build with ``-virtio-vga`` and ``-bootoptions serialdebug,ui=gui,windowsdisplay=virtio``, then append ``--virtio`` to the smoke test. The device adapter copies all damaged software regions before issuing updates and supports either clipped partial updates or a full-frame transfer. Its caller must select a device that accepts opaque ARGB pixel values. Nova selects the full-frame fallback for VirtIO until its non-origin source offset is corrected; other devices must opt into partial updates only after their update semantics are verified. For wallpaper coverage, include ``NovaAssets``, add ``wallpaper=nova`` to the boot options, and append ``--wallpaper <bin/NovaAssets/NOVA.BMP>`` to the test command.

To compare the procedural wallpaper's x86 framebuffer to the host preview, build a 640x480 image with ``-autolaunch-off -video -video-width 640 -video-height 480 -bootoptions serialdebug,ui=gui,windowsdisplay=multiboot,wallpaper=mosa,wallpaper-only=1`` and run:

.. code-block:: text

   dotnet run --project Source/Mosa.Tool.WallpaperPreview -- <preview-directory> 640 480
   python Diagnostics/Test-Harness-Tools/DeveloperValidation/X86NovaWallpaperSmoke.py <qemu-system-i386> <image.img> <preview-directory>/mosa-640x480.png

The smoke test compares all framebuffer channels, allowing a small tolerance for platform-dependent rounding. It does not evaluate visual similarity to the artwork.

A host-side synthetic console benchmark can be run with:

.. code-block:: text

   dotnet run -c Release --project Diagnostics/WindowsConsoleBenchmark/WindowsConsoleBenchmark.csproj

The experimental ``Mosa.Windows.WindowManager`` groups a client and title-bar surface for focus, hit testing, movement, resizing and lifecycle operations. Draw into those surfaces and invalidate their changed regions through the compositor; use the manager rather than manipulating the paired windows' geometry, visibility or stacking independently. ``WindowTitleBar`` can draw a cached-glyph title and hit-test close, minimize and maximize controls; callers apply the resulting action and invalidate changed decorations. The manager and compositor require serialized access.

``Taskbar`` and ``StartMenu`` provide reusable overlay surfaces and local-coordinate hit testing. The shell registers window indicators, updates their visibility and redraws after focus or menu changes; it owns the actions and must remove indicators when closing their windows. The taskbar and menu do not perform application input dispatch.

After the x86 Windows desktop starts, ``ScreenConsole`` and supported ``System.Console`` output are routed to its terminal. The ``console`` shell command exercises this path. Early boot and console mode retain the platform console. Output is byte-oriented as before; individual strings are batched, but callers must serialize multi-call escape sequences and avoid console writes from interrupt handlers. Sink installation and replacement require a synchronized handoff with console writers.

The desktop event loop owns keyboard input. A scheduled worker can call ``System.Console.ReadLine`` to request a line from the focused terminal; the worker sleeps until Enter is pressed. Lines are limited to 1,024 characters, and a second concurrent reader is rejected. Calling it from the desktop event loop is also rejected because that would prevent keyboard dispatch. The input provider must be installed or replaced only with a synchronized handoff while no readers are active.

The x86 desktop's ``bench`` command performs native 100-, 1,000-, 10,000- and 100,000-line bursts, followed by a 100-scroll comparison. Synthetic text is processed and drawn off-screen; the visible terminal retains its running message until results are ready. Labeled text-processing and scrolling results are appended without clearing the terminal or its history. Presentation timings measure repainting the visible progress frame over the same damaged area. Each named test has three measured runs; the terminal reports best (fastest), average (arithmetic mean), and worst (slowest) durations in milliseconds, plus the scroll image-comparison result. Drawing and presentation samples use the final 100,000-line burst's frame. These are cold-inclusive measurements, not warmup-adjusted results. With ``serialdebug`` enabled it also reports frames, glyphs, copied pixels, damage rectangles, framebuffer bytes and device-transfer bytes. The smoke test can run it with ``--benchmark`` and verifies one presentation per burst, matching terminal values and identical final scroll pixels. Framebuffer bytes count dirty software pixels written; VirtIO's device-transfer bytes also include its full-frame transfer. The benchmark intentionally runs synchronously and makes the desktop unresponsive until it finishes. Timing is platform-counter dependent and includes virtualization overhead under QEMU; compare results only on equivalent setups.

One x86 QEMU sample at ``-o9`` with a 640x480 Multiboot framebuffer and a 3,579,545 Hz counter processed 100,000 lines in 32,088,875 ticks. Its final rasterization took 112,559 ticks, composition and presentation took 318,831 ticks, and one frame rasterized 1,702 glyphs and wrote 871,424 framebuffer bytes. The 100-scroll comparison took 4,826,817 ticks incrementally versus 10,278,594 ticks with full redraws, with identical final pixels. These are single emulated measurements, not hardware guarantees.

Serial output retains counter-tick samples and summary statistics so the smoke test can verify the best/mean/worst calculations and millisecond conversion. Stress Manager is a separate asynchronous workload demonstration, not a benchmark; turn its workers off before comparing terminal benchmark results.

A display backend implements ``Mosa.Windows.IDisplay``. The compositor calls ``Present`` once per damaged frame with its completed opaque ARGB backbuffer and a batch of clipped rectangles. The surface and rectangle array are borrowed: the backend must complete all reads before returning and must not modify or retain either object. The backend handles its own pixel-format conversion, hardware transfers and synchronization; scanout can still tear. This contract permits a VirtIO backend to batch transfers without exposing device details to the compositor.

To verify that startup does not depend on the input DLL filename, build the solution and run
``python Diagnostics/DeveloperValidation/RenamedEntryBoot.py``. It compiles renamed Nova
assemblies, checks their entry symbols, and boots x86, x64 UEFI, and ARM32 images in QEMU.
It accepts ``--optimization 0`` through ``9``, plus ``--bin-dir``, ``--qemu-dir``, ``--firmware``, and
``--timeout`` overrides. The x86 and ARM32 checks exercise normal runtime startup; the x64 check exercises
Limine startup. Temporary images and logs are removed when the test finishes.

Host-side x64 compiler regressions can be run with ``dotnet test Source/Mosa.Compiler.x64.xUnit/Mosa.Compiler.x64.xUnit.csproj``.

*************
Unit Testing
*************

Compiler xUnit tests
~~~~~~~~~~~~~~~~~~~~

Platform-specific compiler tests live in ``Mosa.Compiler.x86.xUnit``,
``Mosa.Compiler.x64.xUnit``, ``Mosa.Compiler.ARM32.xUnit``, and
``Mosa.Compiler.ARM64.xUnit``. Platform-independent compiler and linker tests
remain in ``Mosa.Compiler.Framework.xUnit``. The ARM64 extended multiply tests
are skipped until the corresponding backend instructions are available.

Quick validation
~~~~~~~~~~~~~~~~

The bare-metal runner computes expected results on the host. x86 is supported; x64 and selected ARM32 tests are experimental. The cross-architecture checks below compile methods but do not execute them. A filter selects tests to execute, but the runner still compiles a complete bootable test image. An unmatched filter fails rather than reporting a successful empty run.

Building ``Mosa.Utility.UnitTests`` also builds ``Mosa.UnitTests`` so host discovery and the bare-metal test assembly stay in sync. If the runner reports that a discovered method is missing from the compiled test assemblies, rebuild these projects together rather than mixing binaries from different builds. The platform-specific bare-metal runner and plug assemblies must also be built before execution; the script below builds all required projects.

From the repository root, with the .NET SDK, PowerShell and QEMU installed, run:

.. code-block:: powershell

	./Diagnostics/DeveloperValidation/QuickValidation.ps1

By default this builds the required projects, checks ``CallOrderI4I4_2`` on x86 at optimization level 0, and executes its x86 tests in QEMU. Override ``-CompileFilter``, ``-TestFilter`` and ``-Optimization`` for another test. Method compilation uses MOSA names (``Type::Method``); unit-test discovery uses reflection names (``Type.Method``). Use ``-CompileOnly`` to omit QEMU execution. Output and errors are printed to the console and the script exits nonzero on failure.

Optionally include other architectures in the compile-only checks; execution remains x86:

.. code-block:: powershell

	./Diagnostics/DeveloperValidation/QuickValidation.ps1 -Platforms x86,x64,ARM32

To isolate both .NET build artifacts and MOSA output from the shared ``bin`` and temporary folders:

.. code-block:: powershell

	./Diagnostics/DeveloperValidation/QuickValidation.ps1 -OutputRoot /absolute/path/to/validation

The output root must be dedicated to the run; concurrent runs should use distinct roots. Builds can also specify absolute ``MosaOutputPath`` and ``MosaIntermediateRoot`` MSBuild properties directly. The latter is a root under which each project gets its own intermediate directory.

For a compile-only check without the script, build ``Mosa.Tool.Compiler`` and a bootable entry assembly, then run:

.. code-block:: bash

	dotnet bin/Mosa.Tool.Compiler.dll bin/Mosa.BareMetal.TestWorld.ARM32.dll -arm32 -o0 -check -compile-filter 'CallOrderTests::CallOrderI4I4_2'

``-compile-filter`` is a case-sensitive substring of the MOSA method's full name, including its type. Matching compilable methods are compiled individually; no image is linked or executed, dependencies are not compiled as a test, and no output binary is produced. No matches or a compilation error return a nonzero exit code. This check is not a substitute for whole-image compilation or execution. The entry assembly must have a valid startup method and its runtime and plug assemblies must be available.

Direct IR execution
~~~~~~~~~~~~~~~~~~~

The runner can inject a test-defined IR rewriting stage after CIL decoding, before optimization and platform lowering. Build a separate assembly referencing ``Mosa.Utility.UnitTests`` and implement a public, parameterless subclass of ``DirectIRTestStage``. Override ``Rewrite`` to modify ``BasicBlocks`` and return the number of replacements. Select exactly one unit-test method and provide the assembly and fully qualified stage name:

.. code-block:: bash

	dotnet bin/Mosa.Utility.UnitTests.dll -filter 'MyTests.MyMethod' -ir-stage path/to/Stages.dll MyNamespace.MyStage -o0 -check

The stage runs only for that selected method and must report at least one replacement. The runner fails if the method is not compiled or the stage reports no replacements. The test author must ensure the replacement has the intended types and semantics and that host expected results are appropriate; this interface does not verify equivalence. Generated code is executed by the bare-metal runner; ARM32 execution is subject to the selected-test restrictions above.

``QuickValidation.ps1`` also accepts ``-IRStageAssembly`` and ``-IRStageType`` together to inject a stage during its execution step; its compile-only checks do not use the stage.

To check the extension point itself, run ``./Diagnostics/DeveloperValidation/DirectIRValidation.ps1`` from the repository root. This builds a sample stage and checks successful execution, observable behavioral failures, and invalid stage and selection errors in x86 QEMU. Pass ``-Optimization`` to choose the optimization level.

*********************************
Selective instruction generation
*********************************

Run the generator from ``Source`` with ``--architecture IR``, ``x86``, ``x64``, ``ARM32`` or ``ARM64`` to update only that target's generated files. For example:

.. code-block:: bash

	cd Source
	dotnet run --project Mosa.Utility.SourceCodeGenerator -- --architecture ARM32

Without the option it generates all targets, as before. Invalid arguments return a nonzero exit code.
