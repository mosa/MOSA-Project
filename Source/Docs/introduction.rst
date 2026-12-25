
.. include:: build-status.rst

############
Introduction
############

MOSA is an open-source project for building systems in .NET that run natively
on bare metal or inside a virtual machine. It brings a compiler, runtime,
kernel and device drivers together so you can explore how managed code can
power an operating system without a conventional host OS.

.. figure:: images/nova-desktop.png
   :alt: Nova's graphical desktop running in QEMU, with its taskbar visible
   :align: center

   Nova's experimental x86 desktop running on MOSA in QEMU.

What you can explore
********************

* **Native compilation:** MOSA compiles .NET intermediate language into machine
  code, with optimizations and support for multiple target architectures.
* **A managed operating system:** the kernel, runtime, device framework and
  drivers provide the foundation for bootable applications.
* **Nova:** try a console or a supported x64 graphical desktop with windows,
  terminals, a task manager and a file explorer. The x86 desktop remains experimental.
* **Developer tools:** launch images in QEMU, inspect compiler output and debug
  running code.

Start with :doc:`getting-started` to build MOSA and launch Nova, or visit
:doc:`demos` to learn what the desktop can do. MOSA is a work in progress,
not a production operating system.

**************
Current Status
**************

The target platforms are:

- 32-bit x86
- 64-bit x86 (x64; supported)
- 32-bit ARMv8+ (in early development)
- 64-bit ARMv8+ (in early development)

Nova's supported x64 desktop and multicore scheduler are validated in QEMU and on a physical BIOS PXE system with four
logical processors across two physical cores. CPU graphs, mouse input and
responsive stress workloads were confirmed. Hardware and firmware requirements
still apply, and multicore GC remains unsupported; see :doc:`demos`.

The MOSA compiler supports most object and non-object oriented code, including but not limited to:

- Generic Code (e.g. List<T>)
- Delegates (static and non-static) and with optional parameters
- Exception Handling (try, finally, and catch code blocks)

The MOSA compiler seeks to provide high quality code generation using the following optimizations (non-exhaustive):

- Constant Folding and Propagation
- Strength Reduction optimization
- Dead Code Elimination
- Single Static Assignment (SSA)
- Global Value Numbering / Common Subexpression Elimination
- Sparse Conditional Constant Propagation
- Inlined Expansion
- Loop-Invariant Code Motion
- Null Check Elimination
- Devirtualization
- Block Reordering
- Greedy Register Allocation

For an exhaustive list, see :doc:`compiler-optimizations` which also gives a description of each of these optimizations.
