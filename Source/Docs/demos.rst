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

The ``Graphical.Nova.x86`` scripts display the default background at 1280x720 using VMware SVGA; the image preserves its aspect ratio with black side bars. This is a static background, not yet an interactive desktop. The original artwork is ``Source/Mosa.BareMetal.Nova/Assets/Designer.png``. The bare-metal renderer uses the preconverted, uncompressed 24-bit ``NOVA.BMP`` alongside it; replace both when changing the artwork. The build copies the bitmap into ``bin/NovaAssets``, and the script includes it in the disk image. Graphical mode is not yet available on x64 or ARM32; ARM32 selects console mode automatically.

TestWorld
=========

TestWorld demonstrates MOSA features and is mainly used for testing and debugging.

.. image:: images/mosa-demo-testworld.png

Starter
=======

Starter is a small example project that you can use as a starting point for your own MOSA application.

.. image:: images/mosa-demo-starter.png
