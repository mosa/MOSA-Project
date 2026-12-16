# x86 secondary-processor QEMU probe

From the repository root, run:

```powershell
.\Tests\Test-Harness-Tools\X86SecondaryProcessorProbe\Run.ps1
.\Tests\Test-Harness-Tools\X86SecondaryProcessorProbe\RunMulti.ps1
```

These disposable BIOS floppy probes boot QEMU TCG and send INIT and SIPI using PIT channel 2 to provide nominal 10 ms and 200 microsecond delays. `Run.ps1` exercises a small prototype and the preassembled kernel trampoline on APIC ID 1, with a disposable handoff and page tables. It checks acknowledgement after paging and APIC ID validation, and rejection of invalid handoff version, page-directory address, stack bounds, and APIC ID. One-CPU runs must not acknowledge.

`RunMulti.ps1` starts APIC IDs 1, 2 and 3 from distinct copies of the kernel trampoline, each with a private handoff and stack. It tests sequential and deferred acknowledgements. In an additional case, test-only real-mode code holds the first processor before its trampoline until the second has acknowledged, then releases it; the boot processor confirms the first acknowledgement is still absent while it is held. Four CPUs must acknowledge all three secondaries; with three CPUs the first two must acknowledge while the third remains absent; with one CPU the first startup must fail. Pages and handoffs are not reused. This controlled delay does not test the MOSA kernel's timeout or recovery logic.

In PIC timer cases, the probe installs a disposable IDT, remaps the PIC, enables PIT channel 0 interrupts on the boot processor, and verifies timer ticks during each INIT/SIPI sequence and afterward without changing the boot processor's local APIC SVR or LINT registers. A three-CPU run distinguishes an absent processor from an interrupt failure. Separate negative cases mask IRQ0 before startup or during the first startup sequence, and must report an interrupt failure.

These are not MOSA kernel boots or tests of the kernel's startup code, resource ownership, interrupt/exception handling, or scheduler. They use fixed, disposable test memory; the PIC test configures its own routing and does not establish that the MOSA kernel's interrupt routing works during startup. The other cases run with interrupts disabled. PIT timing and APIC behavior on physical hardware and other virtual machines remain unverified. Acknowledgements are published immediately before the halt loop; they are not independent observations that the processors have executed HLT. Files are created in unique temporary directories and removed afterward; pass `-OutputRoot` to choose their parent directory.
