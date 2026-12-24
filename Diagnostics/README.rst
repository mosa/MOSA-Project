Diagnostics
============

This directory contains internal validation tools and supporting notes. QEMU
checks and synthetic host tests provide bounded evidence for the scenarios they
exercise; they are not general physical-hardware certification. Compilation-only
checks do not execute code. Keep detailed procedures and tool limitations here,
not in the user-facing Sphinx documentation.

Internal guides
---------------

.. toctree::
   :maxdepth: 2

   DeveloperValidation/README
   HardwareTesting/README
   FontConverter/README
   X64UefiBoot/README

The standalone trampoline experiments are documented in
``X86SecondaryProcessorProbe/README.md``. The tools are not all supported
product workflows. Read each guide's scope, prerequisites, and limitations
before running a test, especially tests that build images, boot QEMU, deploy to
a machine, or manipulate processor state.
