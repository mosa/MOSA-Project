***************
Getting started
***************

Want to see .NET code run without a conventional operating system? Build MOSA
and boot Nova in QEMU. The supported x64 desktop offers windows, terminals,
a taskbar, Threads Monitor and a read-only File Explorer. The x86 desktop remains
experimental.

Prerequisites
=============

* The `.NET 10 SDK <https://dotnet.microsoft.com/download>`__ or a later compatible SDK.
* `Git <https://git-scm.com/>`__ to clone the repository.
* `QEMU <https://www.qemu.org/>`__ to run Nova. Windows builds can use the
  QEMU executables bundled in ``Tools/qemu``; on Linux install QEMU through
  your distribution.

You can use the command line on Windows or Linux, or open the solution in a
version of `Visual Studio <https://visualstudio.microsoft.com/>`__ that supports
the .NET 10 SDK.

Get the source and build
========================

Clone the repository:

.. code-block:: bash

   git clone https://github.com/mosa/MOSA-Project
   cd MOSA-Project

On Windows, build the main solution:

.. code-block:: powershell

   dotnet build Source/Mosa.sln

On Linux, use the solution that excludes Windows-only tools:

.. code-block:: bash

   dotnet build Source/Mosa.Linux.sln

Build outputs are placed in the repository's ``bin`` directory.

Run Nova
========

From the repository root, launch the supported x64 desktop:

.. code-block:: text

   Windows: Demos\Run-BareMetal.Nova.Graphical.SMP.x64.bat
   Linux:   bash Demos/Linux/Run-BareMetal.Nova.Graphical.x64.sh

For the experimental x86 desktop, use the corresponding ``x86`` scripts.
The launcher compiles Nova into a bootable image and starts QEMU. The Windows
script uses four processors and a procedural wallpaper; the Linux script defaults
to one processor.
Once the desktop appears, try **Threads**, **Files**, or a terminal from the
Nova menu. See :doc:`demos` for the desktop's features and limitations, and
for console launchers for x86, x64 and ARM32. An experimental ARM32 framebuffer
preview is also available, but does not yet provide keyboard or mouse input.

Create your own project
=======================

MOSA also provides NuGet templates. To install them and create a kernel project:

.. code-block:: bash

   dotnet new install Mosa.Templates
   dotnet new mosakrnl -o MyMosaKernel
   cd MyMosaKernel
   dotnet build

The ``mosakrnl`` template targets multiple architectures. See the
:doc:`launcher documentation <tool-launcher>` for building and running an image.
