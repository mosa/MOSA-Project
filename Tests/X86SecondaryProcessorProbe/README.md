# x86 secondary-processor QEMU probe

From the repository root, run:

```powershell
.\Tests\X86SecondaryProcessorProbe\Run.ps1
.\Tests\X86SecondaryProcessorProbe\RunMulti.ps1
```

These disposable BIOS floppy probes boot QEMU TCG and send INIT and SIPI using PIT channel 2 to provide nominal 10 ms and 200 microsecond delays. `Run.ps1` exercises a small prototype and the preassembled kernel trampoline on APIC ID 1, with a disposable handoff and page tables. It checks acknowledgement after paging and APIC ID validation, and rejection of invalid handoff version, page-directory address, stack bounds, and APIC ID. One-CPU runs must not acknowledge.

`RunMulti.ps1` starts APIC IDs 1, 2 and 3 from distinct copies of the kernel trampoline, each with a private handoff and stack. It tests both sequential acknowledgement and sending all startup sequences before waiting for any acknowledgement. Four CPUs must acknowledge all three secondaries; with three CPUs the first two must acknowledge while the third remains absent; with one CPU the first startup must fail. The pages and handoffs are not reused. The probe does not deliberately delay a processor or demonstrate recovery from an actual late arrival.

These are not MOSA kernel boots or tests of the kernel's startup code, resource ownership, interrupt/exception handling, or scheduler. They use fixed, disposable test memory. They do not change PIC or LINT routing and run with interrupts disabled, so they do not demonstrate that PIC interrupts still work during multicore startup. PIT timing and APIC behavior on physical hardware and other virtual machines remain unverified. Acknowledgements are published immediately before the halt loop; they are not independent observations that the processors have executed HLT. Files are created in unique temporary directories and removed afterward; pass `-OutputRoot` to choose their parent directory.
