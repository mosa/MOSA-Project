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

Nova offers a console and an experimental x86 graphical desktop. Run a ``Nova.Console`` script for x86, x64, or ARM32. Console mode can also be selected with the boot option ``novaui=consolemode``. The x86 console scripts request four processors and start the console on the scheduler. SMP is enabled by default on supported x86 boots; use ``secondary-processors=0`` to disable it and run console mode directly. The x64 and ARM32 Nova paths do not yet provide equivalent secondary-processor support. Nova's x64 console uses its own small Limine shell, while ARM32 currently provides output without keyboard input.

The Windows and Linux ``Nova.Graphical.x86`` scripts launch the experimental compositor desktop with the packaged Nova wallpaper, QEMU VirtIO VGA and a 1280x720 boot framebuffer. They request four processors by default using ``-cores 4``. With the scheduler enabled, ordinary threads created through ``Scheduler.CreateThread`` are assigned round-robin across online processor slots; Nova also renders wallpaper rows with processor-pinned worker threads. A lightweight startup panel appears before the desktop thread is scheduled, then reports wallpaper loading, wallpaper drawing, and window creation until the first desktop frame is ready. The ``Nova.Graphical.SMP.x86`` scripts remain available as equivalent explicit SMP launchers. Other desktop rendering, device coordination and multicore GC remain experimental and are not production-ready. The original artwork is ``Source/Mosa.BareMetal.Nova/Assets/Designer.png`` (the updated Designer (5) artwork). The bare-metal renderer uses the preconverted, uncompressed 24-bit ``NOVA.BMP`` alongside it; replace both when changing the artwork. The bitmap is generated using high-quality bicubic resizing of a centered 16:9 crop of the original PNG. The build copies the bitmap into ``bin/NovaAssets`` and the scripts include it in the disk image.

For a fixed standard VGA framebuffer use ``-video -video-width 640 -video-height 480 -bootoptions serialdebug,novaui=windows``. With ``-virtio-vga`` and ``windowsdisplay=virtio`` Nova uses the boot resolution (640x480 if unavailable) and requires an online VirtIO GPU. ``windowsdisplay=auto`` falls back to the boot framebuffer; ``windowsdisplay=multiboot`` explicitly selects it.

Live resizing requires a QEMU frontend that sends VirtIO display events. Nova checks for new sizes once per second and accepts dimensions from 320x240 through 1920x1080. The VirtIO path transfers the entire frame for every damaged frame because non-origin transfers are unreliable. Manually built images use a gradient unless ``NovaAssets`` is included and ``wallpaper=nova`` is specified; an absent or invalid bitmap aborts startup. The wallpaper scales to cover the display with a centered crop.

Click **Stress**, **Tasks** or **Files** on the right side of the bottom taskbar to open or reopen Stress Test Manager, Task Manager or File Explorer. These applications are also in the **Nova** menu at the bottom left. Drag the 26-pixel title bar to move a window. Drag a window's bottom-right grip to resize it; terminals preserve their history and applications keep their state. The taskbar compresses its buttons to fit and highlights the focused window. Click a minimized application's button to restore it.

* **Task Manager** refreshes the active thread list about once per second while visible. Page Up and Page Down navigate the list. The CPU and Memory graphs retain the last 60 samples. CPU measures non-idle scheduler timer ticks across processors and needs two readings. Memory measures pages in the physical page allocator, not per-thread memory; total, used, and free ``Mb`` appear below the Memory graph. The aligned thread columns are scheduler **Slot**, unique **Thread ID**, assigned processor **Core** (``-`` when unassigned), **State**, accumulated non-idle scheduler dispatch **Ticks**, and thread **Name** (``Unnamed`` when none is assigned). Set ``Thread.Name`` directly or use a named ``Scheduler.CreateThread`` overload. Active thread and total-core counts appear below the thread list. Idle scheduler threads and threads in explicit idle waits do not accrue dispatch ticks. ``ShowThreads`` prints a one-time thread listing in the console or either graphical shell.
* **Stress Test Manager** runs four named workloads on real scheduler threads: integer mixing, prime search, memory sweeping, and buffer checksums. Click **All on**, **All off**, or an individual **On/Off** button; keyboard shortcuts are **A**, **O**, and **1-4**. Thread IDs match Task Manager and completed batches show progress. Closing turns every worker off; minimizing keeps work running. Off pauses workers in idle waits, and reopening reuses the same threads and bounded buffers (256 KiB each), avoiding repeated thread/stack allocation. Open **Tasks** to observe CPU usage, thread count and ticks. Worker buffers remain allocated while paused.
* **File Explorer** browses FAT volumes without writing to disk. Select a directory and press Enter to open it, Backspace to go up, or F5 to refresh. The selected entry shows size or directory information, attributes and first cluster.
* **New terminal**, **Boot console**, **Main terminal** and **About** open the other desktop windows. The read-only boot console retains captured startup output across closing and reopening; it excludes serial debug output and reports truncation. Terminals retain up to 1,024 rows of history. Page Up and Page Down navigate scrollback; click the right-hand scrollbar track to page or drag its thumb to choose a position. Typing returns to the latest output, and ``clear`` clears history.

The main terminal supports resizing, maximizing, and the ``console`` and ``bench`` commands. ``bench`` runs each named terminal benchmark three times and appends best, average and worst durations in milliseconds without clearing history. Tests are text writes at four line counts, off-screen text drawing, visible progress-frame presentation, incremental scrolling and full-redraw scrolling. Best means fastest; lower times are better. It runs synchronously, so the desktop is unresponsive until it finishes. Additional terminals support ``help`` and ``clear``. Both graphical shells support the case-insensitive commands ``ShowCPU``, ``ShowISA``, ``ShowPCI``, ``ShowDisks`` and ``ShowFS``. Reports go directly to the requesting terminal without redirecting background writers. Physical scanout can tear. Graphical mode is not yet available on x64 or ARM32: x64 uses a separate minimal Limine boot and console path without the x86 desktop's kernel services, while ARM32 selects console mode automatically.

Other bare-metal projects
=========================

TestWorld remains a test and debugging image; see :doc:`unit-tests` for its
smoke checks. Starter's source remains available as a small example, and
``Mosa.Templates`` provides a template for new MOSA projects. Neither has a
launcher script in ``Demos``.
