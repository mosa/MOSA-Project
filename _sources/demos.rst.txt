#####
Demos
#####

MOSA includes four demo applications: CoolWorld, Nova, TestWorld, and Starter.

Running a demo
==============

Build MOSA first and install QEMU. Then choose a script in the ``Demos`` folder: use a ``.bat`` file on Windows or a ``.sh`` file on Linux. See :doc:`getting-started` for build instructions.

For example, to start the x86 CoolWorld console from the repository root:

.. code-block:: text

   Windows: Demos\Run-BareMetal.Console.CoolWorld.x86.bat
   Linux:   bash Demos/Run-BareMetal.Console.CoolWorld.x86.sh

CoolWorld
=========

CoolWorld is MOSA's flagship demo. The x86 version offers a console with a shell or a graphical desktop. Choose a ``Console.CoolWorld.x86`` or ``Graphical.CoolWorld.x86`` script to try either mode.

Experimental console demos are also available for x64 and ARM32. The x64 console supports a few commands: ``help``, ``clear``, ``echo``, and ``quit``. ARM32 displays console output but does not yet support keyboard input.

The screenshots below show the x86 demo.

Console mode:

.. image:: images/mosa-demo-coolworld-console.png

Graphical mode:

.. image:: images/mosa-demo-coolworld-graphical.png

Nova
====

Nova is a starting point based on CoolWorld's console. Run a ``Console.Nova`` script for x86, x64, or ARM32. Console mode can also be selected with the boot option ``novaui=consolemode``. Like CoolWorld, Nova's x64 console uses its own small Limine shell, while ARM32 currently provides output without keyboard input.

The Windows and Linux ``Graphical.Nova.x86`` scripts launch the experimental compositor desktop at 1280x720 with the packaged Nova wallpaper. The original artwork is ``Source/Mosa.BareMetal.Nova/Assets/Designer.png``. The bare-metal renderer uses the preconverted, uncompressed 24-bit ``NOVA.BMP`` alongside it; replace both when changing the artwork. The build copies the bitmap into ``bin/NovaAssets`` and the scripts include it in the disk image.

The compositor demonstration is also available on x86 with ``-video -video-width 640 -video-height 480 -bootoptions serialdebug,novaui=windows``. The scripts use QEMU's standard VGA device and a boot-provided, page-aligned 32-bit RGB framebuffer. Alternatively, use ``-virtio-vga`` and add ``windowsdisplay=virtio`` to the boot options to select an online VirtIO GPU at 640x480; startup aborts if the device is unavailable. ``windowsdisplay=auto`` prefers an online VirtIO GPU and otherwise uses the boot framebuffer; ``windowsdisplay=multiboot`` explicitly selects the boot framebuffer. The VirtIO path currently transfers the full frame for every damaged frame because the driver does not provide correct non-origin transfers. Manually built images use a gradient unless ``NovaAssets`` is included and ``wallpaper=nova`` is specified; an absent or invalid bitmap aborts startup. The wallpaper is scaled once with preserved aspect ratio.

Use Start to create independent terminals, open the read-only boot console, reopen the main terminal, or open About. The boot console retains the captured startup screen output across closing and reopening; it does not include serial debug output. The bounded capture reports if it was truncated. Terminal windows can be moved, minimized, restored from the taskbar, and closed. The main terminal additionally supports resizing and maximizing; its shell includes the console, benchmark, and concurrent-input demonstrations, while additional terminals support ``help``, ``clear``, and ``echo``. The number of additional windows is bounded by the available taskbar width. Page Up and Page Down navigate terminal scrollback; typing in a shell returns to the latest output. This is not yet a complete desktop, and physical scanout can tear. Graphical mode is not yet available on x64 or ARM32: x64 uses a separate minimal Limine boot and console path without the x86 desktop's kernel services, while ARM32 selects console mode automatically.

TestWorld
=========

TestWorld demonstrates MOSA features and is mainly used for testing and debugging.

.. image:: images/mosa-demo-testworld.png

Starter
=======

Starter is a small example project that you can use as a starting point for your own MOSA application.

.. image:: images/mosa-demo-starter.png
