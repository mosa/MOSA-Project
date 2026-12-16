#####
Demos
#####

MOSA includes three demo applications: CoolWorld, TestWorld, and Starter.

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

TestWorld
=========

TestWorld demonstrates MOSA features and is mainly used for testing and debugging.

.. image:: images/mosa-demo-testworld.png

Starter
=======

Starter is a small example project that you can use as a starting point for your own MOSA application.

.. image:: images/mosa-demo-starter.png
