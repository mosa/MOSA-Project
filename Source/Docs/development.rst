###########
Development
###########

*******************
Scheduler priorities
*******************

The bare-metal scheduler exposes ``SchedulerPriority.Low``, ``Medium`` and ``High``. Threads default to Medium; use the priority overloads of ``Scheduler.CreateThread``, ``CreateThreadOnProcessor`` or ``CreateRecyclableThreadOnProcessor`` to set it before a thread becomes runnable. An existing kernel ``Thread.Priority`` can also be changed, and ``ThreadSnapshot.Priority`` reports the observed category. ``Scheduler.ParallelFor`` workers inherit the caller's priority for each invocation. Its optional worker-name overload labels each assigned worker with a one-based instance number; the name remains until that worker is assigned another job.

Internally Low, Medium and High use values 3, 5 and 7 respectively. Each value is the maximum number of timer ticks in a turn; an explicit yield, sleep, termination or idle wait ends the turn early. The scheduler scans runnable threads in round-robin order on each processor, so a lower-priority runnable thread is not skipped by higher-priority threads. A priority change takes effect when the next turn begins. Scheduling remains processor-bound and priorities do not guarantee wall-clock latency or resolve priority inversion on shared locks.

********************
Desktop development
********************

The desktop display adapter copies damaged software regions before issuing updates and supports clipped partial updates or a full-frame transfer. The caller must select a device that accepts opaque ARGB pixels. Nova uses the full-frame fallback for VirtIO until its non-origin source offset is corrected; other devices should opt into partial updates only after their update semantics are verified.

The experimental ``Mosa.Windows.WindowManager`` groups a client and title-bar surface for focus, hit testing, movement, resizing and lifecycle operations. Draw into those surfaces and invalidate their changed regions through the compositor; use the manager rather than manipulating the paired windows' geometry, visibility or stacking independently. ``WindowTitleBar`` can draw a cached-glyph title and hit-test close, minimize and maximize controls; callers apply the resulting action and invalidate changed decorations. The manager and compositor require serialized access.

``Taskbar`` and ``StartMenu`` provide reusable overlay surfaces and local-coordinate hit testing. The shell registers window indicators, updates their visibility and redraws after focus or menu changes; it owns the actions and must remove indicators when closing their windows. The taskbar and menu do not perform application input dispatch.

After the x86 Windows desktop starts, ``ScreenConsole`` and supported ``System.Console`` output are routed to its terminal. The ``console`` shell command exercises this path. Early boot and console mode retain the platform console. Output is byte-oriented as before; individual strings are batched, but callers must serialize multi-call escape sequences and avoid console writes from interrupt handlers. Sink installation and replacement require a synchronized handoff with console writers.

The desktop event loop owns keyboard input. A scheduled worker can call ``System.Console.ReadLine`` to request a line from the focused terminal; the worker sleeps until Enter is pressed. Lines are limited to 1,024 characters, and a second concurrent reader is rejected. Calling it from the desktop event loop is also rejected because that would prevent keyboard dispatch. The input provider must be installed or replaced only with a synchronized handoff while no readers are active.

The x86 desktop's ``bench`` command performs native 100-, 1,000-, 10,000- and 100,000-line bursts, followed by a 100-scroll comparison. Synthetic text is processed and drawn off-screen; the visible terminal retains its running message until results are ready. Labeled text-processing and scrolling results are appended without clearing the terminal or its history. Presentation timings measure repainting the visible progress frame over the same damaged area. Each named test has three measured runs; the terminal reports best (fastest), average (arithmetic mean), and worst (slowest) durations in milliseconds, plus the scroll image-comparison result. Drawing and presentation samples use the final 100,000-line burst's frame. These are cold-inclusive measurements, not warmup-adjusted results. With ``serialdebug`` enabled it also reports frames, glyphs, copied pixels, damage rectangles, framebuffer bytes and device-transfer bytes. Framebuffer bytes count dirty software pixels written; VirtIO's device-transfer bytes also include its full-frame transfer. The benchmark intentionally runs synchronously and makes the desktop unresponsive until it finishes. Timing is platform-counter dependent and includes virtualization overhead under QEMU; compare results only on equivalent setups.

One x86 QEMU sample at ``-o9`` with a 640x480 Multiboot framebuffer and a 3,579,545 Hz counter processed 100,000 lines in 32,088,875 ticks. Its final rasterization took 112,559 ticks, composition and presentation took 318,831 ticks, and one frame rasterized 1,702 glyphs and wrote 871,424 framebuffer bytes. The 100-scroll comparison took 4,826,817 ticks incrementally versus 10,278,594 ticks with full redraws, with identical final pixels. These are single emulated measurements, not hardware guarantees.

Serial output retains counter-tick samples and summary statistics for best/mean/worst calculations and millisecond conversion. Stress Manager is a separate asynchronous workload demonstration, not a benchmark; turn its workers off before comparing terminal benchmark results.

A display backend implements ``Mosa.Windows.IDisplay``. The compositor calls ``Present`` once per damaged frame with its completed opaque ARGB backbuffer and a batch of clipped rectangles. The surface and rectangle array are borrowed: the backend must complete all reads before returning and must not modify or retain either object. The backend handles its own pixel-format conversion, hardware transfers and synchronization; scanout can still tear. This contract permits a VirtIO backend to batch transfers without exposing device details to the compositor.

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

Direct IR execution
~~~~~~~~~~~~~~~~~~~

The runner can inject a test-defined IR rewriting stage after CIL decoding, before optimization and platform lowering. Build a separate assembly referencing ``Mosa.Utility.UnitTests`` and implement a public, parameterless subclass of ``DirectIRTestStage``. Override ``Rewrite`` to modify ``BasicBlocks`` and return the number of replacements. Select exactly one unit-test method and provide the assembly and fully qualified stage name:

.. code-block:: bash

	dotnet bin/Mosa.Utility.UnitTests.dll -filter 'MyTests.MyMethod' -ir-stage path/to/Stages.dll MyNamespace.MyStage -o0 -check

The stage runs only for that selected method and must report at least one replacement. The runner fails if the method is not compiled or the stage reports no replacements. The test author must ensure the replacement has the intended types and semantics and that host expected results are appropriate; this interface does not verify equivalence. Generated code is executed by the bare-metal runner; ARM32 execution is subject to the selected-test restrictions above.

*********************************
Selective instruction generation
*********************************

Run the generator from ``Source`` with ``--architecture IR``, ``x86``, ``x64``, ``ARM32`` or ``ARM64`` to update only that target's generated files. For example:

.. code-block:: bash

	cd Source
	dotnet run --project Mosa.Utility.SourceCodeGenerator -- --architecture ARM32

Without the option it generates all targets, as before. Invalid arguments return a nonzero exit code.
