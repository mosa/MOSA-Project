#####
Demos
#####

Nova is MOSA's supported demo application. The Starter and TestWorld demo
launch scripts have been removed; their source projects remain in the repository
for development and testing.

Running a demo
==============

Build MOSA first and install QEMU. Nova's Windows launch scripts are in
``Demos`` and its Linux scripts are in ``Demos/Linux``. See
:doc:`getting-started` for build instructions.

To start the x86 Nova console from the repository root::

   Windows: Demos\Run-BareMetal.Nova.Console.x86.bat
   Linux:   bash Demos/Linux/Run-BareMetal.Nova.Console.x86.sh

Nova
====

Nova offers a console and experimental x86 and x64 graphical desktops. Run a ``Nova.Console`` script for x86, x64, or ARM32. Console mode can also be selected with the boot option ``novaui=consolemode``. The x86 console scripts request four processors and start the console on the scheduler. SMP is enabled by default on supported x86 boots; use ``secondary-processors=0`` to disable it and run console mode directly. The x64 graphical desktop has a separate experimental SMP opt-in; ARM32 does not yet provide equivalent secondary-processor support. Nova's x64 console uses its own small Limine shell, while ARM32 currently provides output without keyboard input.

To try the single-processor x64 graphical desktop in QEMU, run::

   Windows: Demos\Run-BareMetal.Nova.Graphical.x64.bat
   Linux:   bash Demos/Linux/Run-BareMetal.Nova.Graphical.x64.sh

These scripts use UEFI, 512 MiB of guest memory and the Limine boot framebuffer. This path is experimental and has not been validated on physical hardware. The x64 ACPI PM performance counter is available when supported by firmware. The framebuffer has a fixed boot-time resolution. The existing x64 console scripts remain the default console path.

To exercise the experimental multicore desktop in Windows QEMU, build the solution and run::

   python Diagnostics\DeveloperValidation\X64NovaDesktopSmoke.py --processors 4 --optimization 0

The test checks scheduler work, periodic interrupts and concurrent page remaps on each processor, as well as desktop input and rendering. The SMP path currently requires compatible Intel xAPIC and ACPI timer emulation; multicore GC stop and physical hardware are not validated. The normal graphical scripts remain single-processor.

.. figure:: images/nova-desktop.png
   :alt: Nova's graphical desktop running in QEMU, showing the wallpaper and taskbar
   :align: center

   Nova's x86 desktop with its packaged wallpaper, captured in QEMU.

The Linux ``Nova.Graphical.x86`` script uses the packaged wallpaper; the Windows and Linux ``Nova.Graphical.SMP.x86`` scripts use a procedural wallpaper. All launch the experimental desktop with QEMU VirtIO VGA, a 1280x720 boot framebuffer and four processors by default. With the scheduler enabled, ordinary threads created through ``Scheduler.CreateThread`` are assigned round-robin across online processor slots; Nova also renders wallpaper rows with processor-pinned worker threads. A lightweight panel displays ``Desktop launching...`` as soon as kernel memory and framebuffer access are ready, before device discovery and before the desktop thread is scheduled. It then reports wallpaper loading, wallpaper drawing, and window creation until the first desktop frame is ready. Desktop rendering, device coordination and multicore GC remain experimental and are not production-ready. The original artwork is ``Source/Mosa.BareMetal.Nova/Assets/Designer.png`` (the updated Designer (5) artwork). The bare-metal renderer uses the preconverted, uncompressed 24-bit ``NOVA.BMP`` alongside it; replace both when changing the artwork. The bitmap is generated using high-quality bicubic resizing of a centered 16:9 crop of the original PNG. The build copies the bitmap into ``bin/NovaAssets``; include it in the disk image when selecting the packaged wallpaper.

For a fixed standard VGA framebuffer use ``-video -video-width 640 -video-height 480 -bootoptions serialdebug,novaui=windows``. With ``-virtio-vga`` and ``windowsdisplay=virtio`` Nova uses the boot resolution (640x480 if unavailable) and requires an online VirtIO GPU. ``windowsdisplay=auto`` falls back to the boot framebuffer; ``windowsdisplay=multiboot`` explicitly selects it.

Live resizing requires a QEMU frontend that reports new VirtIO scanout dimensions. Nova polls display information once per second even without a fresh event. It accepts dimensions of at least 320x240 pixels, up to 4096 pixels on either axis and a total of 4096x2160 pixels; this includes 4K displays in landscape or portrait. Larger dimensions are not applied. The graphical demo scripts allocate 512 MiB of guest memory for large displays; use ``-memory 512`` or more when launching manually. Large resolutions require more memory and can render slowly. Fullscreen that only scales the host window without changing the guest dimensions does not require regeneration. The VirtIO path transfers the entire frame for every damaged frame because non-origin transfers are unreliable. Manually built images use a gradient unless ``NovaAssets`` is included and ``wallpaper=nova`` is specified; an absent or invalid bitmap aborts startup. The bitmap wallpaper scales to cover the display with a centered crop.

The experimental ``wallpaper=mosa`` boot option displays the desktop over a fast, dark indigo-to-blue startup gradient matching the early lighting preview's palette, and generates the procedural wallpaper on a worker after the first frame. Initial lighting and completed waves appear progressively without exposing a concurrently written surface. After each accepted display resize, the currently displayed background is scaled to the new screen instead of being replaced by the plain startup gradient. Progressive lighting and wave previews remain enabled until the first full wallpaper completes; subsequent resizes preserve the completed wallpaper until its replacement is ready. Stale results are discarded and the newest size is regenerated. VirtIO keeps the old scanout visible until the first resized frame has been uploaded, rather than displaying an empty replacement resource. The System Console reports wallpaper creation time in seconds with one decimal place (including allocation, rendering, scheduling and any progressive-presentation waits); it excludes time waiting for the worker to accept a request. It does not require ``NOVA.BMP``. The Windows and Linux ``Nova.Graphical.SMP.x86`` scripts select this procedural wallpaper and omit ``-include NovaAssets``. The original bitmap and default gradient remain available; to select the bitmap, pass ``-include NovaAssets -bootoptions serialdebug,novaui=windows,windowsdisplay=virtio,wallpaper=nova``. To display the background without any windows or cursor for comparison, add ``wallpaper-only=1`` alongside ``novaui=windows,wallpaper=mosa``. This demonstration presents the cached background once and redraws after a supported display resize. See :doc:`software-graphics` for the renderer, font license and host preview.

Threads Monitor opens in the upper-right corner, Memory Monitor in the lower-left and CPU Performance Monitor in the lower-right at startup; the main terminal starts minimized and can be restored from its taskbar button. When the procedural wallpaper is selected, a separate window shows a green progress bar and percentage for completed preparation and rendering stages until the wallpaper is ready. The percentage is stage-based, not a time estimate; startup before the first desktop frame has its own progress panel. Rendering uses scheduler workers for separate wave bands when processors are available. The windows are arranged without overlap on smaller displays. Click **Stress**, **Threads**, **CPU**, **Memory** or **Files** on the right side of the bottom taskbar to open or reopen the corresponding tool. Threads Monitor, CPU Performance Monitor, Memory Monitor and File Explorer are also in the **Start** menu at the bottom left. Drag the 26-pixel title bar to move a window. Drag a window's right edge, bottom edge or bottom-right corner to resize it; terminals preserve their history and applications keep their state. The taskbar compresses its buttons to fit and highlights the focused window. Its right-hand CPU indicator is a green graphical utilization meter with a compact percentage inside, using the same non-idle utilization as CPU Performance Monitor even when that window is hidden; ``--`` means a second sample is not yet available. Click a minimized application's button to restore it.

The taskbar shows the system clock at the far right in 24-hour ``HH:mm`` format, next to the CPU indicator. It uses the guest's hardware real-time clock (as configured by QEMU), not elapsed time since boot, and updates when the minute changes.

Open **System console** from the **Nova** menu to view read-only desktop status history. It records startup, the initial display device and dimensions, first-frame presentation, wallpaper completion, and important warnings. Resize messages show the old and new sizes and the signed width and height differences in pixels; a second message marks presentation of the resized desktop. There are no per-frame or routine polling messages. Use Page Up, Page Down or the scrollbar to browse the bounded 1,024-line history. Closing hides the console without discarding history; reopening restores it, and its taskbar button restores it when minimized. The separate **Boot console** retains the original boot output.

System-console timestamps show elapsed seconds with one decimal place. On supported x86 boots, the 64-bit HPET uptime clock starts during early kernel platform initialization, before device services and the desktop; bootloader time and the earliest setup preceding clock discovery are excluded. It is independent of wall-clock changes and the short wrapping performance counter. Without a supported HPET, messages explicitly show ``time unavailable``. Existing serial diagnostics remain available with ``serialdebug``.

* **CPU Performance Monitor** displays a separate 60-second CPU utilization graph, refreshed about once per second from non-idle scheduler timer ticks across processors. Its grid scrolls as new samples arrive. Open it from **Start** or the **CPU** taskbar button.
* **Memory Monitor** shows physical page allocator usage and the signed net change in used memory between samples, not per-thread usage. Positive values indicate more used memory and negative values indicate releases. Samples are taken about once per second; a delayed sample covers a longer interval. The delta is unavailable until two comparable readings exist, or after the total capacity changes.
* **Threads Monitor** lists every thread except the scheduler's per-core idle threads. Open it from **Start** or the **Threads** taskbar button. Columns are **Thread ID**, **CPU %**, total running **Time (s)**, **State**, **Core** and **Name**. It is sorted by CPU % (highest first) by default; click **CPU %**, **Name** or **Thread ID** in the sort bar or the column headers, or press **C**, **N** or **I**. Page Up and Page Down navigate the list. CPU % is the share of all processors' scheduler timer ticks that the thread was running during the last sample (about one second), so 100% means every processor. It shows ``--`` until a thread has been seen in two consecutive samples. Time counts timer ticks during which the thread was running, converted to seconds using the measured timer rate, so it is accurate to about one timer tick; it shows ``--`` until the rate has been measured. Threads without names appear as ``Unnamed``. ``ShowThreads`` prints a one-time thread listing in the console or either graphical shell.
* **Stress Test Manager** runs four named workloads on real scheduler threads: integer mixing, prime search, memory sweeping, and buffer checksums. Click **All on**, **All off**, or an individual **On/Off** button; keyboard shortcuts are **A**, **O**, and **1-4**. **Random** (or **R**) cycles each worker independently at intervals of one to five seconds. Turning a worker off manually or choosing **All off** disables random cycling; closing also stops all workers, while minimizing keeps work running. Thread IDs match Threads Monitor and completed batches show progress. Off pauses workers in idle waits, and reopening reuses the same threads and bounded buffers (256 KiB each), avoiding repeated thread/stack allocation. Worker buffers remain allocated while paused.
* **File Explorer** browses FAT volumes without writing to disk. Select a directory and press Enter to open it, Backspace to go up, or F5 to refresh. The selected entry shows size or directory information, attributes and first cluster.
* **New terminal**, **Boot console**, **Main terminal** and **About** open the other desktop windows. The read-only boot console retains captured startup output across closing and reopening; it excludes serial debug output and reports truncation. Terminals retain up to 1,024 rows of history. Page Up and Page Down navigate scrollback; click the right-hand scrollbar track to page or drag its thumb to choose a position. Typing returns to the latest output, and ``clear`` clears history.

The main terminal supports resizing, maximizing, and the ``console`` and ``bench`` commands. ``bench`` runs each named terminal benchmark three times and appends best, average and worst durations in milliseconds without clearing history. Tests are text writes at four line counts, off-screen text drawing, visible progress-frame presentation, incremental scrolling and full-redraw scrolling. Best means fastest; lower times are better. It runs synchronously, so the desktop is unresponsive until it finishes. Additional terminals support ``help`` and ``clear``. Both graphical shells support the case-insensitive commands ``ShowCPU``, ``ShowISA``, ``ShowPCI``, ``ShowDisks`` and ``ShowFS``. Reports go directly to the requesting terminal without redirecting background writers. Physical scanout can tear. ARM32 selects console mode automatically.

Other bare-metal projects
=========================

TestWorld remains a test and debugging image; see :doc:`unit-tests` for its
smoke checks. Starter's source remains available as a small example, and
``Mosa.Templates`` provides a template for new MOSA projects. Neither has a
launcher script in ``Demos``.
