###########
Development
###########

************
Demo testing
************

The experimental CoolWorld consoles can be smoke-tested using Python and QEMU with already-built console-mode images:

.. code-block:: text

   python Tests/Test-Harness-Tools/DeveloperValidation/ARM32CoolWorldSmoke.py <qemu-system-arm> <image.bin> <output-directory>
   python Tests/Test-Harness-Tools/DeveloperValidation/X64CoolWorldSmoke.py <qemu-system-x86_64> <edk2-x86_64-code.fd> <image> <output-directory>

Build the ARM32 image with ``-arm32 -bin -autolaunch-off -bootoptions serialdebug``. ARM32 CoolWorld selects the serial console automatically because its graphical desktop and keyboard input are not supported. Build the x64 image with ``-bootoptions coolworldui=consolemode``. For compiler validation, build and test each image at both ``-o0`` and ``-oMax``. These smoke tests verify boot and console output; the x64 test also exercises keyboard commands and framebuffer updates.

The ARM32 test also checks memory initialization and that the clear-screen sequence moves the cursor home. Console cursor APIs use zero-based coordinates, while ANSI positions are one-based; omitted or zero ANSI position parameters select the first row or column.

To check the x86 graphical desktop, build a CoolWorld x86 disk image with ``-autolaunch-off -img -vmware-svga -include Include`` from the output directory, then run:

.. code-block:: text

   python Tests/Test-Harness-Tools/DeveloperValidation/X86CoolWorldGraphicsSmoke.py <qemu-system-i386> <image.img>

The test boots QEMU with VMware SVGA and checks the rendered 1280x720 framebuffer. To exercise the VirtIO GPU driver instead, build with ``-autolaunch-off -img -virtio-vga -include Include`` and append ``--virtio`` to the smoke-test command. The test does not cover desktop input.

For Nova's x86 background, build a disk image with ``-autolaunch-off -vmware-svga -include NovaAssets -bootoptions serialdebug`` from the output directory, then run:

.. code-block:: text

   python Tests/Test-Harness-Tools/DeveloperValidation/X86NovaBackgroundSmoke.py <qemu-system-i386> <image.img> <bin/NovaAssets/NOVA.BMP>

The test compares every framebuffer pixel with the packaged bitmap. To test missing-image handling, build without ``-include NovaAssets`` and append ``--expect-missing`` to the test command.

For the experimental Nova compositor, build an x86 image with ``-autolaunch-off -video -video-width 640 -video-height 480 -bootoptions serialdebug,novaui=windows``, then run:

.. code-block:: text

   python Tests/Test-Harness-Tools/DeveloperValidation/X86NovaWindowsSmoke.py <qemu-system-i386> <image.img>

The smoke test checks taskbar presentation, terminal output and scrollback, opening and closing an overlapping window, and resizing, minimizing, maximizing and restoring the terminal with the mouse; it does not validate all desktop features. To test VirtIO, build with ``-virtio-vga`` and ``-bootoptions serialdebug,novaui=windows,windowsdisplay=virtio``, then append ``--virtio`` to the smoke test. The device adapter copies all damaged software regions before issuing updates and supports either clipped partial updates or a full-frame transfer. Its caller must select a device that accepts opaque ARGB pixel values. Nova selects the full-frame fallback for VirtIO until its non-origin source offset is corrected; other devices must opt into partial updates only after their update semantics are verified. For wallpaper coverage, include ``NovaAssets``, add ``wallpaper=nova`` to the boot options, and append ``--wallpaper <bin/NovaAssets/NOVA.BMP>`` to the test command. A host-side synthetic console benchmark can be run with:

.. code-block:: text

   dotnet run -c Release --project Tests/WindowsConsoleBenchmark/WindowsConsoleBenchmark.csproj

The experimental ``Mosa.Windows.WindowManager`` groups a client and title-bar surface for focus, hit testing, movement, resizing and lifecycle operations. Draw into those surfaces and invalidate their changed regions through the compositor; use the manager rather than manipulating the paired windows' geometry, visibility or stacking independently. ``WindowTitleBar`` can draw a cached-glyph title and hit-test close, minimize and maximize controls; callers apply the resulting action and invalidate changed decorations. The manager and compositor require serialized access.

``Taskbar`` and ``StartMenu`` provide reusable overlay surfaces and local-coordinate hit testing. The shell registers window indicators, updates their visibility and redraws after focus or menu changes; it owns the actions and must remove indicators when closing their windows. The taskbar and menu do not perform application input dispatch.

After the x86 Windows desktop starts, ``ScreenConsole`` and supported ``System.Console`` output are routed to its terminal. The ``console`` shell command exercises this path. Early boot and console mode retain the platform console. Output is byte-oriented as before; individual strings are batched, but callers must serialize multi-call escape sequences and avoid console writes from interrupt handlers. Sink installation and replacement require a synchronized handoff with console writers.

The desktop event loop owns keyboard input. A scheduled worker can call ``System.Console.ReadLine`` to request a line from the focused terminal; the worker sleeps until Enter is pressed. The one-shot ``read`` shell command demonstrates this path, including backspace. After starting its reader, the shell defers keyboard consumption until the request is registered so queued keystrokes are not mistaken for shell commands. Lines are limited to 1,024 characters, and a second concurrent reader is rejected. Calling it from the desktop event loop is also rejected because that would prevent keyboard dispatch. The input provider must be installed or replaced only with a synchronized handoff while no readers are active. The QEMU smoke test exercises the line reader and checks its returned value.

The x86 desktop's ``bench`` command performs native 100-, 1,000-, 10,000- and 100,000-line bursts, followed by a 100-scroll comparison. With ``serialdebug`` enabled it reports the platform counter frequency, processing, rasterization and composition/presentation ticks, frames, glyphs, copied pixels, damage rectangles, framebuffer bytes and device-transfer bytes. The smoke test can run it with ``--benchmark`` and verifies one presentation per burst and identical final scroll pixels. Framebuffer bytes count dirty software pixels written; VirtIO's device-transfer bytes also include its full-frame transfer. The benchmark intentionally runs synchronously and makes the desktop unresponsive until it finishes. Timing is platform-counter dependent and includes virtualization overhead under QEMU; compare results only on equivalent setups.

The opt-in x86 desktop starts the kernel scheduler and runs its event loop on a scheduled thread. Its one-shot ``flood`` command starts a second thread that writes 100,000 lines to the terminal, yielding periodically; ``--concurrency`` checks that the terminal renders while the writer is active, then minimizes it, waits for the writer to finish and checks the updated pixels after restoration. This is a cooperative stress test, not a throughput or multicore guarantee. Ordinary scheduler thread slots are not recycled, so the command can be run only once per boot.

One x86 QEMU sample at ``-o9`` with a 640x480 Multiboot framebuffer and a 3,579,545 Hz counter processed 100,000 lines in 32,088,875 ticks. Its final rasterization took 112,559 ticks, composition and presentation took 318,831 ticks, and one frame rasterized 1,702 glyphs and wrote 871,424 framebuffer bytes. The 100-scroll comparison took 4,826,817 ticks incrementally versus 10,278,594 ticks with full redraws, with identical final pixels. These are single emulated measurements, not hardware guarantees.

It reports one sample per burst size and compares 100 incremental scrolls with full redraws, checking that the final pixels agree. It does not measure native MOSA execution or framebuffer presentation; repeat and warm up measurements before drawing performance conclusions.

A display backend implements ``Mosa.Windows.IDisplay``. The compositor calls ``Present`` once per damaged frame with its completed opaque ARGB backbuffer and a batch of clipped rectangles. The surface and rectangle array are borrowed: the backend must complete all reads before returning and must not modify or retain either object. The backend handles its own pixel-format conversion, hardware transfers and synchronization; scanout can still tear. This contract permits a VirtIO backend to batch transfers without exposing device details to the compositor.

To verify that startup does not depend on the input DLL filename, build the solution and run
``python Tests/Test-Harness-Tools/DeveloperValidation/RenamedEntryBoot.py``. It compiles renamed CoolWorld
and Nova assemblies, checks their entry symbols, and boots x86, x64 UEFI, and ARM32 images in QEMU.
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

	./Tests/Test-Harness-Tools/DeveloperValidation/QuickValidation.ps1

By default this builds the required projects, checks ``CallOrderI4I4_2`` on x86 at optimization level 0, and executes its x86 tests in QEMU. Override ``-CompileFilter``, ``-TestFilter`` and ``-Optimization`` for another test. Method compilation uses MOSA names (``Type::Method``); unit-test discovery uses reflection names (``Type.Method``). Use ``-CompileOnly`` to omit QEMU execution. Output and errors are printed to the console and the script exits nonzero on failure.

Optionally include other architectures in the compile-only checks; execution remains x86:

.. code-block:: powershell

	./Tests/Test-Harness-Tools/DeveloperValidation/QuickValidation.ps1 -Platforms x86,x64,ARM32

To isolate both .NET build artifacts and MOSA output from the shared ``bin`` and temporary folders:

.. code-block:: powershell

	./Tests/Test-Harness-Tools/DeveloperValidation/QuickValidation.ps1 -OutputRoot /absolute/path/to/validation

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

To check the extension point itself, run ``./Tests/Test-Harness-Tools/DeveloperValidation/DirectIRValidation.ps1`` from the repository root. This builds a sample stage and checks successful execution, observable behavioral failures, and invalid stage and selection errors in x86 QEMU. Pass ``-Optimization`` to choose the optimization level.

*********************************
Selective instruction generation
*********************************

Run the generator from ``Source`` with ``--architecture IR``, ``x86``, ``x64``, ``ARM32`` or ``ARM64`` to update only that target's generated files. For example:

.. code-block:: bash

	cd Source
	dotnet run --project Mosa.Utility.SourceCodeGenerator -- --architecture ARM32

Without the option it generates all targets, as before. Invalid arguments return a nonzero exit code.
