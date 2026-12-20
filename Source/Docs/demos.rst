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

On Windows, ``Run-BareMetal.Graphical.Nova.x86.bat`` launches the experimental compositor desktop at 1280x720. The Linux ``Graphical.Nova.x86`` script instead displays the static background at 1280x720 using VMware SVGA; the image preserves its aspect ratio with black side bars. The original artwork is ``Source/Mosa.BareMetal.Nova/Assets/Designer.png``. The bare-metal renderer uses the preconverted, uncompressed 24-bit ``NOVA.BMP`` alongside it; replace both when changing the artwork. The build copies the bitmap into ``bin/NovaAssets``.

The experimental compositor demonstration is also available on x86 with ``-video -video-width 640 -video-height 480 -bootoptions serialdebug,novaui=windows``. By default it uses a boot-provided, page-aligned 32-bit RGB framebuffer. Alternatively, use ``-virtio-vga`` and add ``windowsdisplay=virtio`` to the boot options to select an online VirtIO GPU at 640x480; startup aborts if the device is unavailable. ``windowsdisplay=auto`` prefers an online VirtIO GPU and otherwise uses the boot framebuffer; ``windowsdisplay=multiboot`` explicitly selects the boot framebuffer. The VirtIO path currently transfers the full frame for every damaged frame because the driver does not provide correct non-origin transfers. The desktop provides a movable terminal, a small command shell, a taskbar and a start overlay. To use the packaged wallpaper instead of the default gradient, include ``NovaAssets`` in the image and add ``wallpaper=nova`` to the boot options; an absent or invalid bitmap aborts startup. The wallpaper is scaled once with preserved aspect ratio. Drag the terminal's lower-right corner to resize it. Its title-bar buttons minimize and maximize/restore it; the taskbar restores a minimized terminal. The start menu opens an overlapping About window, which can be moved, focused and closed. Page Up and Page Down navigate terminal scrollback; typing returns to the latest output. It is not yet a complete desktop: window management, terminal features and idle scheduling remain under development. Physical scanout can tear. Graphical mode is not yet available on x64 or ARM32; ARM32 selects console mode automatically.

TestWorld
=========

TestWorld demonstrates MOSA features and is mainly used for testing and debugging.

.. image:: images/mosa-demo-testworld.png

Starter
=======

Starter is a small example project that you can use as a starting point for your own MOSA application.

.. image:: images/mosa-demo-starter.png
