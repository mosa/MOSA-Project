x64 UEFI diagnostics
====================

This guide summarizes internal boot-probe options. The companion ``README.md``
contains the detailed run commands and probe-specific behavior. These experiments
are not production acceptance tests. They are QEMU-focused and do not establish
physical hardware safety, general interrupt routing, complete TLB shootdown, GC
coordination, or recovery after a processor stops responding. Quarantine tests
retain bootloader memory and original stacks; the Limine AP-entry NMI/fault
window before the containment IDT is installed is not validated for physical
hardware.

Normal startup
--------------

On x86 BareMetal and supported x64 Limine boots, secondary processors are
enabled by default. Use ``-bootoptions "secondary-processors=0"`` to disable
them. Standard x64 kernel and Nova managed entry points request Limine SMP.
The x64 SMP path requires a compatible Intel xAPIC configuration, auditable
memory types, a working ACPI I/O PM timer, and compatible Limine/ACPI processor
records; it fails closed otherwise. The x64 SMP path does not support multicore
GC stop. Custom Limine entry points are unsupported unless they explicitly opt
into this path.

The ``x64-scheduler-test=1`` option enables a TestWorld scheduler diagnostic.
``Run.ps1 -SchedulerProbe`` checks distinct XMM state across thread switches
with XSAVE; add ``-DisableXsave`` to test the FXSAVE fallback.
For Nova, ``ui=gui`` selects the supported x64 UEFI desktop and its multicore
scheduler; request multiple QEMU processors to exercise SMP.

Boot options
------------

Pass these comma-separated options in ``-bootoptions``. They are internal
experiments and should not be enabled together unless a probe explicitly
requires another option.

* ``x64-ap-inventory-test=1`` inspects the Limine processor inventory without
  releasing APs.
* ``x64-ap-quarantine=1`` releases APs to a native identity-checking trampoline
  that permanently halts them.
* ``x64-ap-managed-test=1`` requires managed quarantine and briefly calls a
  nonallocating managed identity probe before returning to the trampoline.
* ``x64-ap-parallel-test=1`` coordinates a bounded, nonallocating shared-counter
  probe across the BSP and APs; it requires the managed probe and does not
  enable scheduler work.
* ``x64-ap-interrupt-test=1`` exercises SSE setup and a software interrupt on
  each AP before restoring its containment IDT.
* ``x64-ap-mtrr-test=1`` compares each AP's xAPIC base, PAT, and APIC-page MTRR
  type with the BSP on supported Intel CPUs.
* ``x64-ap-apic-register-test=1`` requires the MTRR probe and a proven
  uncached-alias audit; it reads each AP's local APIC ID, version, priorities,
  and routing state under the mapping lock and checks page-table and memory-type
  state.
* ``x64-ap-ipi-test=1`` requires the register probe and temporarily enables a
  quiescent AP's local APIC for two acknowledged IPIs before restoring its
  state. A sender failure stops startup and leaves the AP waiting with the
  shared IDT and mapping retained; this is not recoverable.
* ``x64-ap-ipi-late-test=1`` holds AP interrupts disabled until a shortened
  acknowledgement wait expires, then checks delayed acceptance before fatal
  termination.
* ``x64-ap-tlb-test=1`` checks a remapped private address after an IPI-triggered
  AP-local invalidation.
* ``x64-ap-tlb-failure-test=1`` requires the TLB test and at least two APs. It
  supplies a mismatched replacement value and checks that no later AP is
  released.
* ``x64-apic-register-test=1`` is a read-only BSP APIC register probe. It runs
  only when the Intel memory-type audit succeeds, one firmware processor is
  enabled, and no Limine SMP request exists. It does not attach or configure the
  APIC.

The ``secondary-processors=0`` option takes precedence over test options that
would start APs. The diagnostic options do not establish production shootdown
or frame-reuse safety. APs use protected private stacks; quarantine retains
bootloader memory, original stacks, and the GDT.

TestWorld probes
----------------

The opt-in TestWorld UEFI probe checks software vectors 32, 47, 250, and 255,
interrupt-state restoration, and two QEMU PIT IRQ0 deliveries including
acknowledgment. It checks the APIC base MSR and full-width PAT MSR against the
bundled QEMU/EDK2 configuration without configuring APIC. Limine's RSDP response
is used to validate and inventory firmware MADT processor entries; the enabled
count is distinct from running processors.

A read-only probe checks an existing APIC direct mapping's translation and PAT
type without accessing APIC MMIO. A bounded read-only page-table walk counts
aliases and non-UC PAT types; bundled QEMU/EDK2 reports two aliases and two PAT
conflicts, which do not necessarily represent different effective memory types.
A BSP MTRR snapshot supports validated Intel variable ranges; the
``-IntelMtrrProbe`` expects type UC in bundled QEMU. The optional AP MTRR probe
compares each quarantined AP's xAPIC base, PAT, and APIC-page MTRR type with the
BSP; an injected mismatch checks that subsequent APs are not released.

A sequential AP register probe holds the mapping lock across each AP's read and
return, checks the BSP audit before and after, and verifies the AP's root,
paging mode, memory types, ID, and version. When supported, it records SVR,
priorities, ICR, timer, and LINT routing state; an injected ID mismatch stops
later releases. Audited APIC pages are protected against changes through the
page-table and frame-release APIs, but raw page-table writes and memory-type
changes remain outside that protection. The IPI probe requires the audit,
temporarily enables a quiescent AP's local APIC, and sends two acknowledged
IPIs before restoring its SVR and containment IDT. A separate QEMU probe delays
interrupt acceptance until a shortened sender acknowledgement wait expires;
it does not simulate delayed bus delivery or recovery after the BSP stops.

The CLI ``-Processors`` setting can configure QEMU firmware CPU entries.
``-SecondaryProcessors`` adds a Limine SMP request; Limine starts and parks APs
before kernel entry. MOSA validates the response against the MADT and reports
Limine's parked count, not an independent AP acknowledgement. MOSA protects
bootloader-reclaimable frames and mappings while the request is active,
including large pages that contain them. ``-ApQuarantine`` releases APs
sequentially to a native identity-checking trampoline that acknowledges and
permanently halts each AP. ``-ApManagedProbe`` briefly calls a nonallocating
managed identity check and verifies return to native parking; it does not enable
general managed execution. ``-ApParallelProbe`` waits for every released AP to
enter a managed barrier, then has the BSP and APs update a shared atomic
counter; the exact total and return-to-quarantine acknowledgements are checked.
An injected readiness failure stops later releases. The probe permits
overlapping AP execution, but does not prove simultaneous increments,
allocation, GC, hardware interrupts, or AP scheduling.
