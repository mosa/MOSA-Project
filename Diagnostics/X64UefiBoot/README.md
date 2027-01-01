# x64 UEFI managed boot

This is the detailed command and probe reference. See [README.rst](README.rst)
for the concise boot-option and safety overview.

The x64 UEFI Limine entry now runs the shared MOSA startup pipeline, including
memory allocators, page-table setup, interrupt-manager initialization, device
driver registration, services, and the application's managed entry point. It
imports Limine's memory map and uses the HHDM to access physical pages while
preserving Limine's higher-half kernel mappings. An x64 IDT handles processor
exceptions and legacy PIC vectors. Nova's supported x64 SMP scheduler uses this startup
path; the TestWorld probes run in BSP-only, inventory or quarantine mode instead. The diagnostic enables software
interrupts 32, 47, 250 and spurious vector 255, saved interrupt-state restoration,
two hardware PIC timer interrupts, 32-bit PCI configuration-address port input,
read-only APIC base and PAT MSR checks, and ACPI firmware processor counts. It waits
for these probes and the managed entry banner on COM1. The QEMU test uses `-cpu max` because current x64 code generation emits BMI2 shift
instructions. The UEFI path uses Limine's native protocol and higher-half ELF64 at
`0xffffffff80000000`. The BIOS path remains Multiboot2; the x86 BIOS path is
unchanged.

On Windows, build the solution with a .NET 10 SDK or newer, then run:

```powershell
dotnet build Source\Mosa.sln
.\Diagnostics\X64UefiBoot\Run.ps1
.\Diagnostics\X64UefiBoot\Run.ps1 -Optimization 1
.\Diagnostics\X64UefiBoot\Run.ps1 -Optimization 9
.\Diagnostics\X64UefiBoot\Run.ps1 -IntelMtrrProbe -ApicRegisterProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -ApicRegisterFailureProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -ApicRegisterFailureProbe -IntelMtrrProbe -SecondaryProcessors -Processors 2
.\Diagnostics\X64UefiBoot\Run.ps1 -Optimization 9 -Processors 4
.\Diagnostics\X64UefiBoot\Run.ps1 -Optimization 9 -Processors 4 -SecondaryProcessors
.\Diagnostics\X64UefiBoot\Run.ps1 -Optimization 9 -Processors 4 -IntelMtrrProbe -DefaultSmpStartupProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Optimization 9 -Processors 4 -SecondaryProcessors -ApQuarantine
.\Diagnostics\X64UefiBoot\Run.ps1 -Optimization 9 -Processors 4 -SecondaryProcessors -ApQuarantine -ApManagedProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Optimization 9 -Processors 8 -SecondaryProcessors -ApQuarantine -ApManagedProbe -ApParallelProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Optimization 9 -Processors 8 -SecondaryProcessors -ApQuarantine -ApManagedProbe -ApParallelProbe -ApInterruptProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Processors 4 -SecondaryProcessors -ApQuarantine -ApManagedProbe -ApParallelProbe -ApParallelFailureProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Optimization 9 -Processors 4 -SecondaryProcessors -ApQuarantine -ApManagedProbe -ApInterruptProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Optimization 9 -Processors 4 -SecondaryProcessors -ApQuarantine -ApManagedProbe -IntelMtrrProbe -ApMtrrProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Processors 4 -SecondaryProcessors -ApQuarantine -ApManagedProbe -IntelMtrrProbe -ApMtrrProbe -ApMtrrFailureProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Optimization 9 -Processors 4 -SecondaryProcessors -ApQuarantine -ApManagedProbe -IntelMtrrProbe -ApMtrrProbe -ApApicRegisterProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Processors 4 -SecondaryProcessors -ApQuarantine -ApManagedProbe -IntelMtrrProbe -ApMtrrProbe -ApApicRegisterProbe -ApApicRegisterFailureProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Optimization 9 -Processors 8 -SecondaryProcessors -ApQuarantine -ApManagedProbe -IntelMtrrProbe -ApMtrrProbe -ApApicRegisterProbe -ApIpiProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Optimization 9 -Processors 4 -SecondaryProcessors -ApQuarantine -ApManagedProbe -IntelMtrrProbe -ApMtrrProbe -ApApicRegisterProbe -ApIpiProbe -ApTlbProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Optimization 9 -Processors 4 -SecondaryProcessors -ApQuarantine -ApManagedProbe -IntelMtrrProbe -ApMtrrProbe -ApApicRegisterProbe -ApIpiProbe -ApTimerProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Processors 4 -SecondaryProcessors -ApQuarantine -ApManagedProbe -IntelMtrrProbe -ApMtrrProbe -ApApicRegisterProbe -ApIpiProbe -ApTlbProbe -ApTlbFailureProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Processors 4 -SecondaryProcessors -ApQuarantine -ApManagedProbe -IntelMtrrProbe -ApMtrrProbe -ApApicRegisterProbe -ApIpiProbe -ApIpiFailureProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Processors 4 -SecondaryProcessors -ApQuarantine -ApManagedProbe -IntelMtrrProbe -ApMtrrProbe -ApApicRegisterProbe -ApIpiProbe -ApIpiLateProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Processors 4 -SecondaryProcessors -ApQuarantine -ApManagedProbe -IntelMtrrProbe -ApMtrrProbe -ApApicRegisterProbe -ApIpiProbe -ApIpiPreflightFailureProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Processors 4 -SecondaryProcessors -ApQuarantine -ApManagedProbe -IntelMtrrProbe -ApMtrrProbe -ApApicRegisterProbe -ApIpiProbe -ApIpiCleanupFailureProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Processors 4 -SecondaryProcessors -ApQuarantine -ApManagedProbe -ApManagedFailureProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Processors 2 -SecondaryProcessors -ApQuarantine -ApIdentityFailureProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Processors 2 -SecondaryProcessors -ApQuarantine -ApTimeoutProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Processors 4 -SecondaryProcessors -ApQuarantine -ApExceptionProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -ApQuarantine -ApPrerequisiteProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Processors 4 -SecondaryProcessors -DisableSecondaryProcessors
.\Diagnostics\X64UefiBoot\Run.ps1 -Processors 4 -SecondaryProcessors -ProtectedMappingProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Processors 4 -SecondaryProcessors -NonCanonicalMappingProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -Processors 4 -SecondaryProcessors -ProtectedFrameProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -PageFaultProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -InterruptReturnProbe
.\Diagnostics\X64UefiBoot\Run.ps1 -SchedulerProbe -Optimization 9
.\Diagnostics\X64UefiBoot\Run.ps1 -SchedulerProbe -MemoryMB 2048
.\Diagnostics\X64UefiBoot\Run.ps1 -UnexpectedVectorProbe
```

The test uses the repository's QEMU and EDK2 firmware, builds a fresh GPT
disk image, checks the ELF entry and aligned writable Limine requests, verifies
the exact page-aligned AP trampoline in executable ELF when quarantine is enabled,
and runs QEMU with a hidden console and bounded timeout. It requires the startup and
interrupt-probe serial markers and compares every scaled pixel of the framebuffer
message independently. To test the Nova multicore scheduler, use
`python Diagnostics\DeveloperValidation\X64NovaDesktopSmoke.py --processors 4 --optimization 0`.
To verify SMT, use `--processors 2 --threads 2`; the smoke test checks for four scheduling slots, two physical
cores, and two siblings per core. `--processors 4 --threads 1` checks four distinct cores. The software probe requires an initially empty interrupt queue and
checks and removes its queued vectors 47 and 250. The hardware IRQ probe relies
on QEMU's running PIT, masks other PIC IRQs temporarily and restores the original
masks. The MSR probe checks the expected APIC base and the full 64-bit PAT value
for the bundled QEMU/EDK2 configuration. The processor probe checks the validated
ACPI MADT enabled count against `-Processors`. This diagnostic explicitly disables
Limine SMP by default so its ordinary probes remain BSP-only. `-SecondaryProcessors`
embeds `secondary-processors=1` and asks Limine to start and park secondaries before
kernel entry; unless quarantine is requested, it also selects `x64-ap-inventory-test=1`
so the diagnostic inspects the inventory without starting the scheduler on APs.
`-DefaultSmpStartupProbe` instead omits SMP options and verifies AP startup through the
standard kernel entry; it requires `-IntelMtrrProbe` and at least two processors.
`-DisableSecondaryProcessors` embeds `secondary-processors=0`;
when both switches are supplied, the diagnostic checks that no SMP request is
emitted. The probe checks Limine's aligned, writable processor records, APIC IDs
and ACPI processor UIDs against the MADT, as well as the expected parked count.
Write permission is verified at every page-table level. This count is reported
by Limine, not an independent AP acknowledgement. The kernel protects bootloader-reclaimable frames from release
and rejects changes or new aliases of their mappings while SMP is requested,
including splits of large pages containing those frames. Non-canonical virtual
addresses are rejected before page-table mutation, including aliases that would
otherwise select protected entries. This guard is conservative and can reject
otherwise unrelated mappings sharing a large page. The probe checks protection,
non-canonical aliases and a normal frame release. `-ProtectedMappingProbe`,
`-NonCanonicalMappingProbe` and `-ProtectedFrameProbe` run separate fatal tests
that exercise the actual mapping and frame-release guards. Without another option,
MOSA does not release those processors. `-ApQuarantine` additionally releases APs
one at a time to an experimental native trampoline, verifies each AP's hardware
APIC ID independently, and requires an acknowledgement before proceeding. Each AP
switches to its own aligned 16 KiB stack in the protected boot arena and reports
its stack pointer before acknowledgement, then permanently halts with interrupts
disabled. The original Limine parked count is not an execution count. The additional
`-ApManagedProbe` calls a nonallocating managed method on each AP to report its
hardware APIC ID. The method returns to the native trampoline and the BSP requires
a separate returned-and-parked acknowledgement before continuing. The separate
`-ApParallelProbe` starts each managed AP at a bounded shared barrier; after every
AP reports readiness, the BSP releases the barrier and all participants increment a
shared atomic counter. Each AP also claims a unique slot from the validated Limine
APIC ID inventory, with the BSP in slot zero. Each participant publishes a distinct
value, waits for all publications, and checks every slot. These slots identify candidates
only; they do not mark processors online or enable scheduling. The BSP verifies the exact
counter total, slot claims and each AP's return to quarantine before startup continues.
The diagnostic requires the all-core visibility marker. This bounded atomic exchange does
not establish cache coherency for every access pattern or processor lifetime.
`-ApParallelFailureProbe` injects a readiness failure on the first AP and verifies later
APs are not released. This test permits
concurrent execution but does not prove that the emulator ran the increments in
parallel, and it does not exercise allocation, GC or scheduling on APs. When combined
with `-ApInterruptProbe`, APs perform the software interrupt after the common entry
barrier and restore their own containment IDTRs. The separate `-ApInterruptProbe`
can also be run without the parallel probe. In either mode, each AP enables SSE, checks its code selector,
loads the shared kernel IDT, invokes software vector 255, and restores its private
containment IDT before reporting success. This is not a hardware IRQ, APIC, IPI,
or interrupt-routing test; while the shared IDT is loaded, faults use its normal
fatal handler. These narrowly scoped probes do not run scheduler work or establish
safe concurrent GC. `-ApManagedFailureProbe` injects an incorrect managed identity
and checks that later APs are not released.
`-ApIdentityFailureProbe` intentionally changes the expected ID and requires the
BSP to report a fatal acknowledgement failure before normal startup completes.
`-ApTimeoutProbe` withholds the entry and checks a shortened bounded wait and fatal
timeout; it does not simulate a late AP or validate the production wait duration.
`-ApPrerequisiteProbe` checks that quarantine fails if the SMP request is absent
or disabled. `-ApExceptionProbe` triggers a software breakpoint on the first AP
after acknowledgement and checks that its containment handler reports failure
and the BSP does not release the next AP. The BSP checks previously acknowledged
APs before each release and once at the end; it does not continuously monitor
later failures. The handoff still retains the bootloader's GDT, original stacks
and reclaimable memory. The trampoline installs a containment IDT, but Limine leaves the IDT
undefined at AP entry: an NMI or fault before the IDT is loaded is not contained.
The breakpoint probe is not an NMI test or proof of arbitrary fault containment. The wait uses a
bounded instruction loop rather than a calibrated timeout. This experiment is not
a physical-hardware or recoverable SMP implementation.

A separate probe exercises
direct-map translation and invalid PAT and address rejection using the current
page-table root. It also checks all entries produced by splitting synthetic
large-page descriptors in private temporary tables; those tables are not installed.
Neither probe accesses MMIO.
The APIC mapping probe reports whether an existing direct mapping selects a PAT
entry with the uncacheable type. A bounded read-only page-table walk also counts
all present aliases of the APIC physical page and those whose leaf PAT type is not
UC. The bundled QEMU/EDK2 image must report two aliases and two PAT conflicts;
this alone does not determine the effective memory type or whether another alias
is safe. Private, uninstalled synthetic tables test 4- and 5-level walks, shared
subtrees, large leaves, conflicting PAT types and the walk budget. A separate
read-only BSP MTRR snapshot reports the configured MTRR type for the APIC page on
supported Intel CPUs; unsupported or ambiguous layouts are reported as unavailable.
`-IntelMtrrProbe` selects an Intel-vendor QEMU CPU and requires type 0 (UC).
With `-SecondaryProcessors -ApQuarantine -ApManagedProbe -IntelMtrrProbe -ApMtrrProbe`,
each released AP compares its xAPIC base, PAT and APIC-page MTRR type with the BSP
before returning to quarantine. `-ApMtrrFailureProbe` changes the expected PAT in
memory, not the hardware register, and checks that a mismatch stops later AP releases.
The additional `-ApApicRegisterProbe` checks each AP's local ID and version registers
through the existing direct mapping, one AP at a time. It records SVR, TPR, PPR, ICR,
timer and LINT routing registers after verifying the supported LVT count. The BSP holds the mapping lock
and audits effective UC aliases before releasing each AP and again after its return;
the AP checks its page-table root, paging mode, APIC base, PAT and MTRR around the
read and invalidates its local mapping translation before access. After the first
successful audit, the page-table and frame-release APIs retain protection of the APIC
physical page: existing aliases cannot be remapped and new aliases cannot be created.
The probe checks these guards before releasing an AP. This protection also blocks
changes to a large-page leaf containing the APIC page. `-ApApicRegisterFailureProbe`
injects an incorrect expected ID and checks that later APs are not released. These
guards do not prevent raw page-table writes, PAT or MTRR changes, or firmware changes;
the snapshots alone do not establish persistent effective UC, APIC attachment, IPI
delivery or scheduling.

The separate `-ApIpiProbe` requires that AP register probe and temporarily enables
one quiescent AP's local APIC at a time. It requires masked LVTs and empty pending
and in-service registers, sends two vector 247 IPIs with an EOI and acknowledgement
for each, restores the AP's SVR and containment IDT, and rechecks the APIC and mapping
state before proceeding. On sender failure, the BSP stops with the mapping lock held;
the AP retains the shared IDT and waits with interrupts enabled rather than returning
while an IPI might arrive late. If cleanup verification fails, the AP instead halts with
interrupts disabled and the shared IDT retained. `-ApIpiCleanupFailureProbe` injects this
case after two acknowledgements and checks the BSP stops without releasing later APs.
`-ApIpiPreflightFailureProbe` injects an unmasked timer
LVT into the inspected value, without modifying hardware, and verifies rejection before
any IPI send or later AP release. `-ApIpiFailureProbe` stops after the first acknowledged
IPI and verifies a fatal diagnostic and that no later AP is released. `-ApIpiLateProbe`
keeps AP interrupts disabled until the sender's shortened acknowledgement wait expires,
then enables them and requires an acknowledgement and an active AP handoff before the
BSP stops. It simulates delayed interrupt acceptance, not delayed APIC bus delivery or
an interrupt arriving after the BSP halts. These QEMU-only tests do not establish
recoverable timeouts, general interrupt routing, AP scheduling, TLB shootdown, GC
coordination, or physical hardware safety. The AP wait is intentionally unbounded on
sender failure.

`-ApTimerProbe` additionally checks a one-shot local APIC timer on each AP after the
IPI exchange. It requires a stopped masked timer and calibrates a roughly 10 ms count
against the ACPI I/O PM timer; if that reference is unavailable or does not advance, the
probe fails. It checks that one acknowledged interrupt took at least 8 ms and restores its
divider and masked LVT before returning. The BSP verifies a completion marker for every AP while holding the
existing mapping lock. A timeout or failed cleanup halts the target with the shared IDT
and mapping retained. This does not test periodic preemption or scheduling.

`-ApTlbProbe` additionally primes a private virtual address on each AP, remaps it to a
second retained frame under the mapping lock, and checks that the IPI handler invalidates
the AP's translation and reads the new value. `-ApTlbFailureProbe` changes the replacement
frame's value and verifies detection before another AP is released. The frames remain allocated,
including on failure. This sequential test does not prove a stale translation remained cached or test
unmapping, concurrent initiators, frame reuse, or production TLB shootdown.

The BSP-only effective-UC audit combines the snapshots conservatively: it reports
proven only when the Intel MTRR is UC, every PAT entry is valid and at least one
alias was found. Other combinations are inconclusive; unsupported inspections are
unavailable. The result is a point-in-time classification, not a mapping-lifetime
or cross-CPU coherency guarantee. It does not account for all other memory-type
controls, establish APIC attachment, create a mapping, change firmware routing, or
configure the APIC. Separately, `-IntelMtrrProbe -ApicRegisterProbe` requires a
single processor and no Limine SMP request. It repeats the BSP audit under the
mapping lock and reads the existing direct mapping's APIC ID, version and spurious
vector registers, then rechecks the BSP APIC base, PAT, MTRR type and page-table
root. The bundled QEMU/EDK2 image reports SVR `0x10F`; it is not the vector `0xFF`
that the existing x86 attachment requires, and the probe does not change it. This
one-shot read does not prove lifetime, exclude external firmware changes, write
APIC registers, attach the APIC, or enable IPIs. `-ApicRegisterFailureProbe`
checks rejection when the default QEMU CPU cannot provide the Intel MTRR snapshot,
or when an SMP request is enabled; it requires a deliberate fatal halt.
`-PageFaultProbe` additionally induces a fatal supervisor read of an unmapped
null page and verifies vector 14 and error code 0. `-UnexpectedVectorProbe`
checks fatal reporting of vector 200. `-InterruptReturnProbe` returns to a private
stack with interrupts disabled and checks MXCSR restoration. `-SchedulerProbe`
opts into an isolated single-processor scheduler test: the PIC timer preempts one
worker, both workers yield, immediate and blocked system calls complete, and a
third thread is created after scheduler startup. A map/unmap probe checks that
interrupt states are preserved and that reservations skip an existing mapping;
two workers return and retire, and their MXCSR values survive context switches. It rejects SMP and AP-probe options. These tests
intentionally halt after reporting success; they do not establish general GC or
scheduler safety, full register preservation, or multicore scheduling.
Each fatal probe runs in a separate, deliberately halted boot. The probes do not
validate physical hardware, exception recovery, general managed AP execution, or SMP
scheduling. The script removes its temporary image and terminates only its own QEMU process. Use `-TimeoutSeconds`
to adjust the boot timeout.

To create and inspect an image manually from the repository root:

```powershell
dotnet bin\Mosa.Tool.Launcher.Console.dll bin\Mosa.BareMetal.TestWorld.x64.dll -x64 -o0 -check -uefi -autolaunch-off -o kernel.bin -image disk.img
Tools\qemu\qemu-system-x86_64.exe -machine q35 -cpu max -m 256 -no-reboot -serial stdio -drive if=pflash,format=raw,readonly=on,file=Tools\qemu\share\edk2-x86_64-code.fd -drive format=raw,file=disk.img
```

The launcher creates a GPT image containing a FAT EFI System Partition,
`EFI\BOOT\BOOTX64.EFI`, Limine configuration, and the compiled kernel.
An unspecified UEFI disk size defaults to 64 MiB. The native Limine v4
loader and its exact provenance are documented in `Tools\limine\README.md`.
`-uefi` selects the higher-half ELF64 layout regardless of the configured
base and linker format. The existing `-test` launcher mode looks for the
normal TestWorld `##PASS##` marker and is not appropriate for this milestone.

Disable Secure Boot: the bundled loader is not signed for it. If the marker
does not appear, inspect COM1 output for a missing memory map or unsupported
framebuffer, and confirm the firmware and QEMU paths. A serial success marker
is emitted only after the framebuffer renderer completes. QEMU success does
not establish physical-hardware support; do not write an image to a physical
device without separately verifying the device and boot requirements.
