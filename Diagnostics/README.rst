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

Directory map
-------------

* ``DeveloperValidation/`` contains compiler, unit-test, and QEMU validation
  scripts and their focused probes.
* ``HardwareDebugger/`` contains the remote PXE/serial/power runbook, bench
  profiles, and diagnostic scripts for the Hardware Debugger tool.
* ``HardwareTesting/`` contains the separate automated host-assisted hardware
  build, run, and result-collection workflow.
* ``Test-Harness-Tools/`` contains smoke-test scripts for the test harness.
* ``ElfEntryProbe/``, ``X64UefiBoot/``, ``X86SecondaryProcessorProbe/``, and
  ``X86TrampolineProbe/`` contain standalone boot, entry-point, and processor
  probes. See each directory's README for scope and limitations.
* ``FontConverter/`` contains the font asset conversion utility.
* ``WindowsConsoleBenchmark/`` contains the standalone Windows console
  benchmark; ``RunBenchmarks.ps1`` drives repeated MOSA x86 benchmark boots.

The tools are not all supported product workflows. Read each guide's scope,
prerequisites, and limitations before running a test, especially tests that
build images, boot QEMU, deploy to a machine, or manipulate processor state.
