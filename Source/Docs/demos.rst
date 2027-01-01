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

In QEMU's Windows and Linux window, press **Ctrl+Alt+G** to release the mouse
and keyboard. In full-screen mode, first press **Ctrl+Alt+F** to return to a
window; press **Ctrl+Alt+G** afterward if input is still captured.

To start the x86 Nova console from the repository root::

   Windows: Demos\Run-BareMetal.Nova.Console.x86.bat
   Linux:   bash Demos/Linux/Run-BareMetal.Nova.Console.x86.sh

With serial debugging enabled, Nova's shared console shell emits ``##PASS##``
at its prompt, and its graphical desktop emits it after presenting its first
frame. The separate x64 console shell does not emit this marker. It does not
prove that input, wallpaper completion, or application processors work.
Starter and TestWorld emit the marker after their initial console output.

Nova
====

Nova offers a console, an experimental x86 graphical desktop, and a supported x64 graphical desktop. Console mode is the default; run a ``Nova.Console`` script for x86, x64, or ARM32. Select the graphical desktop with ``-gui`` or the boot option ``ui=gui``; select the console with ``-console`` or ``ui=console``. An explicit ``ui=`` boot option takes precedence over these launcher switches. The x86 console scripts request four processors and start the console on the scheduler. SMP is enabled by default on supported x86 and x64 Limine boots; use ``secondary-processors=0`` to disable it. Nova's x64 graphical desktop uses the supported Limine startup path and requests SMP by default. ARM32 Raspberry Pi 2/3 APs remain parked. ARM64 has experimental per-core GICv3/timer and scheduler hooks targeting QEMU ``virt``, but no bootable Nova target or full-image QEMU validation; do not treat ARM64 SMP as supported. Nova's x64 console uses its own small Limine shell, while ARM32 currently provides output without keyboard input.

To try the x64 graphical desktop in QEMU, run::

   Windows: Demos\Run-BareMetal.Nova.Graphical.SMP.x64.bat
   Linux:   bash Demos/Linux/Run-BareMetal.Nova.Graphical.x64.sh

The Windows SMP script requests four processors and enables the procedural wallpaper. The Linux script defaults to one processor. Both use UEFI and Limine to boot with 512 MiB of guest memory, then use QEMU VirtIO VGA for a resizable desktop. The Windows script centers the window with an initial display size of 80% of the primary work area; add ``-fullscreen`` for the full display or ``-host-screen-off`` for QEMU's default size. The x64 VirtIO path is validated in QEMU, not on physical hardware. The x64 ACPI PM performance counter is available when supported by firmware. The existing x64 console scripts remain the default console path.

The scripts select ``virtio-dma=identity,windowsdisplay=virtio`` in their boot options. The first option explicitly assumes device DMA addresses are physical addresses and that DMA is cache coherent; use it only in a compatible environment without DMA remapping, such as the QEMU configuration above. If overriding ``-bootoptions``, include these options along with any others you need. Without this opt-in, x64 retains the fixed Limine framebuffer and does not initialize the VirtIO GPU.

BIOS x64 disk images also use the Limine protocol and an ELF64 kernel. A physical
BIOS PXE boot reached the Nova desktop at 1680x1050 with four logical processors
online across two physical cores. That test used a compiler option that has since
been removed; it does not validate the current CPU generation settings.
ACPI processor discovery and the performance timer were confirmed, and the boot
reported ``##PASS##``. Mouse interaction was also confirmed on that machine;
this does not establish native USB mouse driver support. The x64 desktop and SMP
path are supported. CPU graphs and responsive stress workloads
were also confirmed on the physical system. Use ``secondary-processors=0`` to
isolate startup problems, or ``secondary-processors=1`` to enable SMP when firmware
discovery works. BIOS boot does not require changing the machine's firmware to
UEFI. Hardware compatibility still depends on firmware and drivers; multicore
GC remains unsupported.

For a requested Limine framebuffer size, use ``-video -video-width 1680
-video-height 1050`` when generating the image. Only modes exposed by the
firmware are available; unsupported requests may fall back to a lower resolution.
Use zero width and height to leave selection to the bootloader.

An experimental ARM32 framebuffer preview can be selected with boot options
``ui=gui,experimental-arm32-desktop=1`` on the QEMU Raspberry Pi 2 model.
It is not an interactive desktop: keyboard, mouse, scheduler-dependent tools,
and timing are not yet available. Leave wallpaper at its default gradient;
procedural wallpaper and background workers require a working scheduler.
ARM64 does not yet have a Nova boot target.

.. figure:: images/nova-desktop.png
   :alt: Nova's graphical desktop with its procedural wallpaper, monitor windows and taskbar
   :align: center

   Nova's x64 desktop running random stress workloads in QEMU.

The Linux ``Nova.Graphical.x86`` script uses the packaged wallpaper; the Windows and Linux ``Nova.Graphical.SMP.x86`` scripts use a procedural wallpaper. The x86 demo scripts launch the experimental desktop with QEMU VirtIO VGA and four processors by default. The Windows SMP script centers a window on the primary monitor with an initial VirtIO size of 80% of its work area's width and height. Add ``-fullscreen`` to use the full display, or ``-host-screen-off`` to use QEMU's default VirtIO size; the Linux scripts request a 1280x720 boot framebuffer. With the scheduler enabled, ordinary threads created through ``Scheduler.CreateThread`` are assigned round-robin across online processor slots; Nova also renders wallpaper rows with processor-pinned worker threads. A lightweight panel displays ``Desktop launching...`` as soon as kernel memory and framebuffer access are ready, before device discovery and before the desktop thread is scheduled. It then reports wallpaper loading, wallpaper drawing, and window creation until the first desktop frame is ready. The x86 graphical desktop remains experimental. The x64 desktop and SMP path are QEMU-validated, and physical BIOS startup was confirmed as described above; multicore GC remains unsupported. The original artwork is ``Source/Mosa.BareMetal.Nova/Assets/Designer.png`` (the updated Designer (5) artwork). The bare-metal renderer uses the preconverted, uncompressed 24-bit ``NOVA.BMP`` alongside it; replace both when changing the artwork. The bitmap is generated using high-quality bicubic resizing of a centered 16:9 crop of the original PNG. The build copies the bitmap into ``bin/NovaAssets``; include it in the disk image when selecting the packaged wallpaper.

For a fixed standard VGA framebuffer use ``-video -video-width 640 -video-height 480 -bootoptions serialdebug,ui=gui`` without requesting VirtIO VGA. On x86, Nova automatically selects VirtIO if available, or the boot framebuffer otherwise; ``windowsdisplay=virtio``, ``windowsdisplay=auto`` and ``windowsdisplay=multiboot`` override that choice. On x64, VirtIO selection also requires the explicit DMA opt-in described above. With VirtIO, Nova starts from the boot resolution (640x480 if unavailable), then checks the current host display size before creating the desktop and starting the wallpaper renderer. This avoids a redundant wallpaper render when the host size already differs at startup. ``windowsdisplay=virtio`` requires an online VirtIO GPU.

For startup troubleshooting without serial output, add ``gui-startup-trace=1`` to the boot options to display detailed progress until the first desktop frame.

Live resizing requires a QEMU frontend that reports new VirtIO scanout dimensions. Nova polls display information once per second even without a fresh event. It accepts dimensions of at least 320x240 pixels, up to 4096 pixels on either axis and a total of 4096x2160 pixels; this includes 4K displays in landscape or portrait. Larger dimensions are not applied. The graphical demo scripts allocate 512 MiB of guest memory for large displays; use ``-memory 512`` or more when launching manually. Large resolutions require more memory and can render slowly. Fullscreen that only scales the host window without changing the guest dimensions does not require regeneration. The VirtIO path transfers the entire frame for every damaged frame because non-origin transfers are unreliable. On x86 the graphical desktop defaults to procedural wallpaper; use ``wallpaper=gradient`` for the gradient, or include ``NovaAssets`` and specify ``wallpaper=nova`` for the bitmap; an absent or invalid bitmap aborts startup. The bitmap wallpaper scales to cover the display with a centered crop.

The procedural wallpaper (the x86 default, or ``wallpaper=mosa``) displays the desktop over a fast, dark indigo-to-blue startup gradient matching the early lighting preview's palette, and generates the procedural wallpaper on a worker after the first frame. Initial lighting and completed waves appear progressively without exposing a concurrently written surface. After each accepted display resize, the currently displayed background is scaled to the new screen instead of being replaced by the plain startup gradient. Progressive lighting and wave previews remain enabled until the first full wallpaper completes; subsequent resizes preserve the completed wallpaper until its replacement is ready. Stale results are discarded and the newest size is regenerated. The display may briefly go blank while VirtIO replaces the framebuffer. The System Console reports wallpaper creation time in seconds with one decimal place (including allocation, rendering, scheduling and any progressive-presentation waits); it excludes time waiting for the worker to accept a request. It does not require ``NOVA.BMP``. The Windows and Linux ``Nova.Graphical.SMP.x86`` scripts use this procedural wallpaper and omit ``-include NovaAssets``. The demo scripts leave serial debugging off; pass ``-bootoptions serialdebug`` to enable it. The original bitmap and default gradient remain available; to select the bitmap, pass ``-include NovaAssets -bootoptions serialdebug,ui=gui,windowsdisplay=virtio,wallpaper=nova``. To display the background without any windows or cursor for comparison, add ``wallpaper-only=1`` alongside ``ui=gui,wallpaper=mosa``. This demonstration presents the cached background once and redraws after a supported display resize. See :doc:`software-graphics` for the renderer, font license and host preview.

A large translucent architecture label in the upper-left corner identifies the running platform as ``x86`` or ``x64``. Windows can cover it when moved or maximized. Threads Monitor opens in the lower-left and CPU Performance Monitor opens on the right at startup. Memory Monitor starts hidden, and the main terminal starts minimized. When the procedural wallpaper is selected, a separate window shows a green progress bar and percentage for completed preparation and rendering stages until the wallpaper is ready. The percentage is stage-based, not a time estimate; startup before the first desktop frame has its own progress panel. Rendering uses scheduler workers for separate wave bands when processors are available. The windows are arranged without overlap on smaller displays. Click **Stress**, **Threads**, **CPU**, **Memory** or **Files** on the right side of the bottom taskbar to open or reopen the corresponding tool. These tools and the Mandelbrot viewer are also in the **Start** menu at the bottom left. Drag the 26-pixel title bar to move a window. Drag a window's right edge, bottom edge or bottom-right corner to resize it; terminals preserve their history and applications keep their state. The taskbar compresses its buttons to fit and highlights the focused window. Its right-hand CPU indicator is a green graphical utilization meter with a compact percentage inside, using the same non-idle utilization as CPU Performance Monitor even when that window is hidden; ``--`` means a second sample is not yet available. Click a minimized application's button to restore it.

The taskbar shows the system clock at the far right in 24-hour ``HH:mm`` format, next to the CPU indicator. It uses the guest's hardware real-time clock (as configured by QEMU), not elapsed time since boot, and updates when the minute changes.

The PS/2 mouse applies movement directly without smoothing or speed scaling.
Corrupt controller bytes are discarded and reported through deferred diagnostics.

When the performance counter is unavailable, desktop metrics refresh on real-time
clock second changes. All monitor windows share one sample per second, so opening
or redrawing Threads Monitor does not insert gaps into the CPU graph.
Stress workers run at Low priority and yield between bounded batches (or
Mandelbrot rows) to leave time for desktop input.

Open **System console** from the **Nova** menu to view read-only desktop status history. It records startup, the initial display device and dimensions, first-frame presentation, wallpaper completion, and important warnings. Resize messages show the old and new sizes and the signed width and height differences in pixels; a second message marks presentation of the resized desktop. There are no per-frame or routine polling messages. Use Page Up, Page Down or the scrollbar to browse the bounded 1,024-line history. Closing hides the console without discarding history; reopening restores it, and its taskbar button restores it when minimized. The separate **Boot console** retains the original boot output.

System-console timestamps show elapsed seconds with one decimal place. On supported x86 boots, the 64-bit HPET uptime clock starts during early kernel platform initialization, before device services and the desktop; bootloader time and the earliest setup preceding clock discovery are excluded. It is independent of wall-clock changes and the short wrapping performance counter. Without a supported HPET, messages explicitly show ``time unavailable``. Existing serial diagnostics remain available with ``serialdebug``.

* **CPU Performance Monitor** displays a separate 60-second CPU utilization graph, refreshed about once per second from non-idle scheduler timer ticks across processors. Its grid scrolls as new samples arrive. Below it are utilization, logical processor count, observed physical core count and the maximum number of active siblings per core. The ``CPU 0`` line shows the boot processor's L1 data, L1 instruction and L2 cache sizes; K and M use multiples of 1,024 bytes. These details show ``--`` when unavailable rather than guessing. The topology and cache lines are hidden in a short window; enlarge it to see them. Open the monitor from **Start** or the **CPU** taskbar button.
* **Memory Monitor** shows physical page allocator usage and the signed net change in used memory between samples, not per-thread usage. Total capacity appears beside the physical memory heading in MB or GB, using binary units (1 MB = 1,024 KB). Used, free and change values are labeled KB (1 KB = 1,024 bytes). The change graph's upper and lower labels show its positive and negative scale limits; the scale adjusts to the largest change in the displayed history. Positive values indicate more used memory and negative values indicate releases. Samples are taken about once per second; a delayed sample covers a longer interval. The delta is unavailable until two comparable readings exist, or after the total capacity changes.
* **Threads Monitor** lists every thread except the scheduler's per-core idle threads. Open it from **Start** or the **Threads** taskbar button. Columns are **ID**, **CPU %**, total running **Time (s)**, **State**, **Core**, **Priority** and **Name**. IDs above 9999 appear as ``####``; use ``ShowThreads`` to see the full IDs. Priority is **Low**, **Med** or **High**; threads default to Med. Higher priority gives a runnable thread a longer turn, but all runnable threads on the same core get turns. Nova's desktop runs at High and its procedural wallpaper work at Low. The monitor displays priority but does not change it. It is sorted by CPU % (highest first) by default; click a column heading to sort by that column, or press **C**, **N** or **I** for CPU, name or ID. The active heading is underlined. Page Up and Page Down navigate the list. CPU % is the share of all processors' scheduler timer ticks that the thread was running during the last sample (about one second), so 100% means every processor. It shows ``--`` until a thread has been seen in two consecutive samples. Time counts timer ticks during which the thread was running, converted to seconds using the measured timer rate, so it is accurate to about one timer tick; it shows ``--`` until the rate has been measured. Threads without names appear as ``Unnamed``. ``ShowThreads`` prints a one-time thread listing in the console or either graphical shell.
* **Stress Test Manager** runs five named workloads on real scheduler threads: integer mixing, prime search, memory sweeping, buffer checksums, and Mandelbrot generation. Enable Mandelbrot like any other workload; its last completed start and end times are elapsed seconds since boot, or ``--`` if the uptime clock is unavailable. Click **All on**, **All off**, or an individual **On/Off** button; keyboard shortcuts are **A**, **O**, and **1-5**. **Random** (or **R**) cycles each worker independently at intervals of one to five seconds. Turning a worker off manually or choosing **All off** disables random cycling; closing the manager also stops all workers, while minimizing keeps work running. Thread IDs match Threads Monitor and completed batches show progress. Individual and random off states pause workers in idle waits. **All off** or closing the manager requests termination; after each worker finishes its current work, its thread is retired and its stack can be reused. Starting again creates new worker threads after retirement completes.
* **Mandelbrot**, in the **Start** menu, opens an independent, resizable viewer. Its progress bar shows completed rows and its time shows elapsed rendering time in seconds, or ``--`` if the uptime clock is unavailable. Click the completed image to zoom in by a factor of two around that point; wait for rendering to finish before zooming again. The previous image remains visible while the next is generated. Closing cancels an unfinished render without affecting Stress Test Manager; minimizing leaves it running.
* **File Explorer** browses FAT volumes without writing to disk. Select a directory and press Enter to open it, Backspace to go up, or F5 to refresh. The selected entry shows size or directory information, attributes and first cluster.
* **New terminal**, **Boot console**, **Main terminal** and **About** open the other desktop windows. The read-only boot console retains captured startup output across closing and reopening; it excludes serial debug output and reports truncation. Terminals retain up to 1,024 rows of history. Page Up and Page Down navigate scrollback; click the right-hand scrollbar track to page or drag its thumb to choose a position. Typing returns to the latest output, and ``clear`` clears history.

The main terminal supports resizing, maximizing, and the ``console`` and ``bench`` commands. ``bench`` runs each named terminal benchmark three times and appends best, average and worst durations in milliseconds without clearing history. Tests are text writes at four line counts, off-screen text drawing, visible progress-frame presentation, incremental scrolling and full-redraw scrolling. Best means fastest; lower times are better. It runs synchronously, so the desktop is unresponsive until it finishes. Use ``help`` to list terminal commands and ``clear`` to clear its history. Both graphical shells support the case-insensitive commands ``ShowCPU``, ``ShowISA``, ``ShowPCI``, ``ShowDisks``, ``ShowFS``, ``ShowThreads`` and ``ShowService``. ``ShowService`` lists registered kernel service names and their count; it is also available in the console shell. Reports go directly to the requesting terminal without redirecting background writers. The Boot and System consoles are read-only, not command terminals. Physical scanout can tear. ARM32 defaults to console mode; its opt-in framebuffer preview is not interactive.

Other bare-metal projects
=========================

TestWorld remains a test and debugging image; see :doc:`unit-tests` for its
smoke checks. Starter's source remains available as a small example, and
``Mosa.Templates`` provides a template for new MOSA projects. Neither has a
launcher script in ``Demos``.
