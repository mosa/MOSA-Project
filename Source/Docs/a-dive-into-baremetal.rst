********************************
A dive into the BareMetal kernel
********************************

Introduction
============

MOSA's platform-agnostic, main kernel implementation is called **BareMetal**. It emerged after wanting to unify all
kernel implementations (which was really x86 and a bit of x64) into 1, and instead implement the platform-specific parts
via **plugs**.

At the end of this document, you'll hopefully understand better how the BareMetal kernel works internally. Let's get
started!

The guide follows the kernel's own lifecycle. It begins with the first C# entry from the runtime, moves through
architecture setup and the boot-memory allocators, and finishes with devices, services, scheduling, garbage collection,
and secondary processors. The details below describe the implementation that exists today, including its experimental
boundaries, rather than a promise of a complete general-purpose operating system.

What is it?
===========

But first, it's wise to tell you exactly what the BareMetal kernel is. To put it simply, it's the main kernel
implementation for MOSA, and abstracts away the **platform-specific details** into separate sub-projects via **plugs**,
like some other projects already do. The primary advantage of doing this being able to keep a relatively clean code base
while being able to port the kernel (and other projects) to other platforms relatively easily.

With that being said, let's focus on the kernel startup process:

Startup
=======

The kernel's initialization process happens in the ``Mosa.Kernel.BareMetal.Startup`` class. It's split into 2 methods:
- ``Initialize()``: For setting up **the platform code used later**, as well as other critical code like the initial
allocator.
- ``EntryPoint()``: For setting up **everything else**, like the main allocator, the HAL, the device drivers, etc...

We'll break down each method individually to find out what actually happens. Let's start with ``Initialize()``:

Startup.Initialize()
====================

.. code-block:: csharp

    Platform.Interrupt.Disable();
    Platform.Setup(stackFrame);

First, we have to disable all interrupts because we don't have an interrupt handler set up (on x86, this is done using
the ``cli`` instruction). Then, we setup early platform-specific code (on x86, this initializes the Multiboot v2
structures). ``stackFrame`` is a ``Pointer`` to the current stack address, its primary use is to retrieve the Multiboot
address and magic number.

.. code-block:: csharp

    BootOptions.Setup();
    Debug.Setup();
    BootStatus.Initalize();

We then proceed to initialize the boot options, which includes both the static ones in ``BootSettings`` and the runtime
ones in the kernel command line. Next, if set in the kernel command line (by ``bootoptions=serialdebug``), we set a
field for later which indicates that serial-based debugging is enabled. It can give us lots of useful insight about
what's happening in real time (like allocations for example). Finally, we initialize static fields in the ``BootStatus``
class, which holds useful information at runtime, like if the GC is enabled for example.

.. code-block:: csharp

    InitialGCMemory.Initialize();

Secondary-processor startup and scheduling on x86 are enabled by default. Use ``secondary-processors=0`` to disable SMP (for example, ``-bootoptions "serialdebug,secondary-processors=0"``). Startup remains limited to a validated Limine-named Multiboot2 handoff with candidate ownership and mapping checks; other bootloader identities fail closed. APs initially park and enter managed scheduling when the BSP starts its scheduler. Device coordination and multicore GC still have the limitations described below.

When startup is requested, the kernel selects distinct low-memory candidates for enabled non-boot xAPIC processors, reserves them in the boot memory map, and checks their initial supervisor identity mappings. Selection stays above the bootstrap frame and both stack sentinel words placed above it by the x86 entry stub, including if they cross a page boundary. If a Multiboot ELF section tag is present, selection excludes ranges overlapping its allocated section addresses and rejects malformed section records. These addresses need not establish the loaded image's complete physical bounds, and the tag may be absent, so this is not an ownership proof. Selection may stop if there are insufficient suitable pages or boot-map entries; if the first page cannot be reserved, no candidate is retained. After page-table initialization, ordinary mapping operations reject attempts to unmap or remap a candidate or create a present alias; repeated identity mappings preserve its supervisor permissions. The gated startup path is wired to use each processor's own candidate and to stop after a failed attempt; the IPI helper checks the destination's vector and mapping. Both the startup loop and the IPI helper reject xAPIC destination ``0xFF``, which denotes a physical broadcast rather than a single processor. The reservations do not enable startup in the normal kernel.

Limine-scoped opt-in QEMU boots reached parked acknowledgements for one, three and seven secondary processors on two-, four- and eight-CPU TestWorld boots, respectively. With both startup and experimental scheduler options enabled, the lock stress probe ran workers on distinct processor slots in two-, four- and eight-CPU QEMU configurations. It primes translations on all cores, remaps and unmaps from each core, poisons old frames, and verifies new mappings and frame release after acknowledgement; it also exercises simultaneous initiators with interrupts disabled. The separate GC-stop IPI does not establish a multicore stop. In a separate test-only build, substituting an absent APIC ID caused an acknowledgement failure and stopped further attempts. Unsupported physical xAPIC destination IDs are skipped without sending IPIs to them, allowing later valid processors to start. These experiments do not validate arbitrary bootloader ownership, physical hardware, IOAPIC routing, long-running GC stress, or late-start recovery.

Before copying the trampoline or sending an IPI, the gated path verifies the current page directory and each page of the page tables, handoff and private stack are present, writable identity mappings with default page-table cache attributes. It scans present page mappings for existing aliases of the trampoline, handoff, stack, page directory and page tables, rejecting unsupported page-directory entries. It records the handoff and stack in the processor inventory and protects their pages, the page directory and page-table pages against ordinary unmapping, remapping and new aliases. The frame allocator also rejects releases overlapping trampoline candidates or registered startup resources, including the directory and tables. These protections remain after acknowledgement or timeout; repeated identity mappings preserve existing entries. The scan is a point-in-time check and the guards do not prevent raw page-table writes, prove initial ownership or allocator concurrency, or verify MTRRs. The handoff is published before startup with a locked x86 compare-exchange on its aligned status field. The boot processor polls the same field with locked reads, while the assembly trampoline writes its acknowledgement before parking. This provides ordering for the tested x86 handoff but does not establish ownership or complete lifetime of its memory.

After entering protected mode and validating the handoff's stack bounds, the trampoline installs a private stack and a 256-entry IDT within its own page before enabling paging. It checks the secondary's CPUID for MSR and local-APIC support, requires an enabled xAPIC with the handoff's physical base, and, when PAT is supported, requires the APIC mapping's PAT entry 3 to be uncacheable. It rejects PAE mode before loading the non-PAE page directory. An isolated QEMU test rejects a mismatched APIC base even when a usable APIC alias is mapped there. These checks do not establish all processor, paging or MTRR requirements. All IDT vectors mark the handoff as failed and halt that processor; the handler is containment, not recovery. The boot processor checks acknowledged handoffs after each startup and again before sending the next IPI; a reported failure stops further attempts and is excluded from the observed parked count. These are point-in-time checks, not continuous monitoring after startup. An isolated QEMU probe exercises a page fault and an NMI delivered after parking. Real-mode and early protected-mode execution before IDT installation are not protected, and stack and page-table lifetime must still be established.

The gated startup path uses the ACPI I/O PM timer for nominal 10 ms INIT and 200 microsecond SIPI delays, 10 ms IPI delivery waits and a two-interval nominal 100 ms acknowledgement deadline. Before each startup attempt it requires a complete 200 microsecond timer interval, rejecting an unavailable or stalled timer before allocating resources or sending an IPI. Independent intervals use the free-running counter without reprogramming PIT channel 2. A separate bounded poll count detects a stalled timer and may stop early; any later failure stops startup without reusing the attempted processor's resources. Preflight cannot prevent later timer failure or prove physical hardware timing.

The boot processor's local APIC attachment preserves firmware settings and accepts masked LINT entries or the observed QEMU ExtINT/NMI routing; unsupported unmasked settings are rejected. The attachment rechecks the captured routing before an IPI, but this is not a general firmware interrupt-routing guarantee.

Before enabling the trampoline, the supported boot path must establish that its complete page is exclusively available to the kernel and remains reserved while any secondary processor could use it. In addition to an unambiguous available firmware map entry and the existing BDA/EBDA and Multiboot exclusions, that requires verified bounds for the loaded kernel image, boot processor stack, bootloader and firmware data, and all allocator-owned memory. The page must remain identity-mapped with the required permissions and memory type; the ordinary mapping guard alone does not establish that lifetime. A timeout does not prove a processor has stopped: the trampoline, handoff and private stack must not be reused until access is demonstrably impossible. These requirements are not yet established by the current candidate scanner.

The PowerShell script ``Diagnostics/DeveloperValidation/SecondaryProcessorGateValidation.ps1`` builds and boots x86 TestWorld in QEMU to check default-off and Limine-scoped opt-in startup, including parked acknowledgements and distinct candidate reservations and mappings with up to eight virtual CPUs. It also verifies that a configured bootstrap stack whose sentinel words cross the highest candidate page causes that page to be rejected. ``Diagnostics/DeveloperValidation/PitTimerValidation.ps1`` boots a separate test image that measures the PM timer helper's 10 ms, 200 microsecond and 50 ms intervals against PIT channel 0, checks invalid interval rejection, and then runs TestWorld. Pass ``-OutputRoot`` to either script to isolate its build and runtime artifacts. Host-side tests in ``Mosa.Kernel.BareMetal.xUnit`` exercise the candidate selector, Multiboot parser and APIC attachment logic with synthetic memory and registers. Those tests do not prove complete ownership, actual firmware routing, hardware IPI delivery or processor startup.

``Diagnostics/DeveloperValidation/SecondaryProcessorStartupProbe.ps1`` reproduces the QEMU-only startup and missing-processor experiments. It builds test-only kernel variants while retaining the production Limine-scoped ownership gate in a uniquely named isolated output directory, never in the normal build output. Separate test-only builds inject a parked failure status or send an NMI to a parked secondary, and check that a failed startup timer, invalid stack or page-table mapping, or an existing stack alias prevents an IPI; modified test state is restored before the rest of the boot where applicable. The NMI test uses test-only raw APIC writes and waits for the trampoline's failure status before checking that later startup stops. Further test-only boots check identity-map retries, deliberate conflicting mappings, and protected frame releases, including after a parked acknowledgement or timeout. The release probes also verify that an unrelated allocated frame can still be released. It also checks that two busy threads on the boot processor observe one another's progress through timer preemption after an eight-CPU startup and after failure paths. This probe checks parked startup and BSP scheduling, not AP scheduling. Test-only injected-failure variants do not claim to validate all physical hardware or the complete GC and interrupt contracts. The script accepts ``-Optimization`` and ``-OutputRoot``; it reports the directory containing its artifacts.


The separate ``Diagnostics/X86SecondaryProcessorProbe/Run.ps1`` starts the preassembled kernel trampoline on a QEMU secondary processor with a disposable handoff and identity-mapped page tables, including an intentional page fault. It also assembles disposable test-only trampoline variants to simulate an absent APIC feature, non-uncacheable PAT entry, x2APIC mode, and PAE mode on the secondary; these are injected register results, not tests of those hardware configurations. ``RunMulti.ps1`` uses distinct trampoline pages and handoffs to start three secondaries in four-CPU QEMU, checks missing-processor cases, holds one secondary until another has acknowledged, and sends an NMI to a parked secondary while checking the others remain parked. Its isolated PIC test also observes timer interrupts during INIT/SIPI without changing the boot processor's local APIC SVR or LINT registers. These are not MOSA kernel boots and do not establish the ownership, kernel interrupt routing, early-transition NMI safety, or resource-lifetime prerequisites above.

There are many allocators in the BareMetal kernel, each having their own specific purpose (we'll explain them in a bit).
This one temporarily allows the use of ``Mosa.Runtime.GC.AllocateMemory()`` method before setting up the true GC
allocator. To do this, it retrieves a platform-defined **memory pool**, which is nothing more than a memory region
(which is itself a memory address delimited by a size in bytes). It doesn't have to be *too* big, but it should be big
*enough* to accomodate for any potential objects created in between that time.

.. code-block:: csharp

    Platform.Initialize();

To conclude this part of the setup, we initialize some more platform-defined structures. On x86, these include the SSE
instruction set, the PIC, the RTC, and the serial controller if the field for enabling serial-based debugging is set.

Now that we've seen the ``Initialize()`` method, let's take a look at the much more interesting ``EntryPoint()`` method:

Startup.EntryPoint()
====================

.. code-block:: csharp

    BootPageAllocator.Setup();

The initial page allocator has a similar concept to the initial GC memory allocator seen above, except this one is used
for allocating platform-defined structures at startup (for example, on x86, this would be the GDT, IDT, etc...). Like
the latter, it takes in a specific **memory pool** defined by the platform kernel implementation.

.. code-block:: csharp

    BootMemoryMap.Setup();
    BootMemoryMap.Dump();

Would you be able to guess what the ``BootMemoryMap.Setup()`` method does? That's right! It sets up the kernel's memory
map. It imports the one defined by the bootloader via Multiboot v2, and imports the platform memory map, i.e. the same
memory pools defined for the ``InitialGCMemory`` allocator and the ``BootPageAllocator``. Then the ``Dump()`` method
simply outputs the memory map to standard output.

.. code-block:: csharp

    PageFrameAllocator.Setup();

This is the first "real" allocator in the kernel. It's a physical page allocator using a **bitmap** (not the image
format, but an actual bit map) to store information about individual pages. It sets the individual page size based on a
platform **page shift**, and defines each page using the now-initialized memory map from above.

.. code-block:: csharp

    PageTable.Setup();
    VirtualPageAllocator.Setup();

The ``PageTable`` class simply acts as a thin wrapper around the ``Platform.PageTable``, so it's not that interesting.
However, we can spot a new allocator here: the ``VirtualPageAllocator``. As its name would suggest, it allocates a
specific number of pages, and maps those to become virtual pages instead of physical pages.

.. code-block:: csharp

    InterruptManager.Setup();

Just like ``PageTable``, the ``InterruptManager`` class is a tiny wrapper around ``Platform.Interrupt``, as well as
``InterruptQueue``. The latter is pretty self-explanatory, it allows interrupts to be queued for execution, so to speak.

.. code-block:: csharp

    GCMemory.Setup();

Yet another allocator! This one is designed to replace the ``InitialGCMemory`` we talked about earlier. Internally, it
uses the ``VirtualPageAllocator``, except it allocates a specified size in **bytes** and keeps track of that and the
number of allocated pages in a separate heap, called the **GC heap**.

.. code-block:: csharp

    VirtualMemoryAllocator.Setup();

The ``VirtualMemoryAllocator`` is almost virtually (no pun intended) identical to the ``GCMemory`` allocator: it
allocates a specific number of pages given a size in bytes, and store that information in a heap. So, what's the
difference? Well, it's that the 2 heaps are different: where the ``GCMemory`` allocator stores the information in its
**GC heap**, the ``VirtualMemoryAllocator`` does so in its **memory heap**. This is an important distinction because
the GC heap is used to keep track of all **automatically** allocated objects so they can be freed when needed, whereas
the memory heap keeps track of all **manually** allocated objects, usually by the kernel or by the end user, so they
can be freed whenever desired.

.. code-block:: csharp

    Scheduler.Setup();

We're **finally** done with allocators. Here, we set up the ``Scheduler``, which time-slices runnable threads.
Current-thread and started state are processor-local. Each processor slot has a private idle thread and stack,
allocated before scheduling begins; non-x86 platforms default to a single slot. The x86 hooks identify the BSP as
slot zero and assign compact slots to acknowledged parked xAPIC processors. Only slot zero is exposed to the scheduler
unless both AP startup and experimental AP scheduling are enabled. Unassigned processors do not receive a managed-entry
address. The platform online processor count includes parked APs; ``Environment.ProcessorCount`` instead reports scheduler
slots that have started (zero before scheduler startup). On x64, ``Platform.GetProcessorCount`` reports configured
scheduler slots before startup, including the BSP and acknowledged parked APs; ``ProcessorInformation.TopologySlotCount``
exposes the initialized slot inventory. The x64 topology decoder prefers CPUID leaves ``0x1F`` and ``0x0B`` and retains
per-slot APIC ID, package/core/sibling identifiers, placement rank, core type, and private L1/L2 sizes when reported.
Unknown topology is represented as one distinct core per slot rather than guessed from APIC IDs. Core type and placement
rank are diagnostic only; scheduling remains pinned and does not yet use topology for placement.

Dispatch scans user slots in bounded round-robin order, falling back to the calling processor's idle thread.
A thread is pinned to one processor for its lifetime. This deliberately avoids migration: another processor cannot
resume its saved stack while the original processor is still switching away from it. Thread creation atomically reserves
a non-idle slot, initializes the stack/context and unique ID, then publishes runnable status. Stack sizes are expressed
in bytes and rounded up to pages. Legacy slots and stacks are not recycled; opt-in recyclable threads can be reclaimed
after verified termination and release of their resources. Exhaustion is reported as a fatal error rather than overwriting
an idle thread. The interrupt dispatch path does not allocate or hold locks across a context switch.

With both experimental x86 boot options enabled, the BSP publishes AP managed-entry addresses when its scheduler starts.
Each AP initializes its scheduler state and enters dispatch. AP idle threads poll for work via scheduler interrupts; AP
running threads do not yet receive a local timer preemption source. AP wakeup, shared allocator, mapping, device, interrupt
and GC coordination require further work before multicore execution can be relied on.

Host tests in ``Mosa.Kernel.BareMetal.xUnit`` exercise concurrent dispatch claims, and the QEMU scheduler probe checks
stack sizes, unique IDs, sixteen returning workers and two preempted BSP threads. The separate lock stress test requires
workers on distinct processor slots when the experimental AP scheduler is enabled.

.. code-block:: csharp

    var hardware = new HardwareAbstractionLayer();
    var deviceService = new DeviceService();

    HAL.Set(hardware);
    HAL.SetInterruptHandler(deviceService.ProcessInterrupt);

This part of the code initializes the HAL (Hardware Abstraction Layer). This is essentially the "man in the middle" of
the OS: it allows parts of the entire OS to intercommunicate. We also initialize our first **service**, and we set our
global interrupt handler to the device service's. We'll get into what services are, and particularly what the
``DeviceService`` is.

.. code-block:: csharp

    deviceService.RegisterDeviceDriver(Setup.GetDeviceDriverRegistryEntries());

As you may have guessed, the ``DeviceService`` is the base service for initializing all **devices** in the system (along
with their corresponding **device drivers**). This line of code does exactly that: it registers all device drivers from
the MOSA device driver framework into the ``DeviceService`` in order to start them.

An interesting point to make is this ``Setup.GetDeviceDriverRegistryEntries()`` method. This method returns a list
of device driver registry entries, which means that you could very well add/remove drivers to/from that list in order to
initialize only certain drivers, or more drivers, if you want.

.. code-block:: csharp

    var serviceManager = new ServiceManager();
    var diskDeviceService = new DiskDeviceService();
    var partitionService = new PartitionService();
    var isaDeviceService = new ISADeviceService();
    var pciDeviceService = new PCIDeviceService();
    var pcService = new PCService();

    serviceManager.AddService(deviceService);
    serviceManager.AddService(diskDeviceService);
    serviceManager.AddService(partitionService);
    serviceManager.AddService(isaDeviceService);
    serviceManager.AddService(pciDeviceService);
    serviceManager.AddService(pcService);

The previous code is then followed by the service initialization code. We create a new ``ServiceManager``, alongside a
bunch of other **services**, and we add them all into the ``ServiceManager``. So, what exactly are services?

In short, services are **background tasks** that fulfill a **specific purpose**, and can be **queried at any time**. A
good example of this is the ``PCService``, or even the aforementioned ``DeviceService``. Indeed, the ``PCService``
fulfills the purpose of handling power management, like shutting down or rebooting the system. This service must be
queryable at any point in time, whenever the user wishes to shut down or reboot their PC. Similarly (but more so
to the end user), the ``DeviceService`` allows querying any initialized device driver in the system. This is
particularly useful if you want to, say, get all ``IGraphicsDevice`` devices in the system, or even get a very specific device
like a ``StandardKeyboard``.

Either way, here, we initialize a total of **5 new services**, all of which most likely need no introduction now. But,
in doubt, here's a short summary of what all the services do:

- ``DeviceService``: Starts and handles all devices in the system (if any), including any **generic** devices.
- ``DiskDeviceService``: Manages all disks in the system.
- ``PartitionService``: Manages all partitions inside a disk.
- ``ISADeviceService``: Starts and handles all ISA devices in the system (if any).
- ``PCIDeviceService``: Starts and handles all PCI devices in the system (if any).
- ``PCService``: Handles power management in the system.

Wait, what's that? **Generic** devices? What are those? To put it simply, they're devices that don't have a specific
**bus** attached to them. A **bus** is typically ISA, PCI, USB, etc... but some devices (or standards) simply don't
have any actual bus connected to them (e.g. **ACPI**). For this, the term "generic devices" was coined to handle all
these devices in the system.

.. code-block:: csharp

    partitionService.CreatePartitionDevices();

    foreach (var partition in deviceService.GetDevices<IPartitionDevice>())
		FileManager.Register(new FatFileSystem(partition.DeviceDriver as IPartitionDevice));

We haven't finished talking about services, though. This part of the code here first **initializes** all partitions
in **all disks**, then iterates over all the partitions to register them as FAT file systems, if they contain one.
Indeed, the ``FileManager.Register()`` method will not actually register the file system if it doesn't contain a valid
FAT (File Allocation Table).

.. code-block:: csharp

    var stdKeyboard = deviceService.GetFirstDevice<StandardKeyboard>().DeviceDriver as IKeyboardDevice;
    if (stdKeyboard == null)
    {
		Console.ForegroundColor = ConsoleColor.Red;
		Console.WriteLine(" [FAIL]");
		Console.WriteLine("No keyboard detected!");

		for (;;)
			HAL.Yield();
    }

    Kernel.Keyboard = new Keyboard(stdKeyboard, new US());

We're almost done. An essential device to initialize is the **keyboard**, which is what we'll do here. Note that, if no
keyboard is detected, the system will **halt**. This is because, currently, MOSA is practically useless for anything
other than for user interaction (it doesn't have any network stack, for example). This restriction is bound to
be removed in the future however.

.. code-block:: csharp

    InterruptManager.SetDeferredHandler(ProcessInterrupt);  // x86
    Platform.Interrupt.Enable();

On x86 and x64, the device driver's fast ``OnInterrupt()`` callback runs in the hardware interrupt handler before the PIC
EOI, so it can acknowledge the device and capture transient state. It must remain bounded and must not allocate managed
memory, block, or perform GC work. IRQ vectors are added to a preallocated FIFO and a scheduler worker calls
``OnDeferredInterrupt()`` for the registered drivers. Drivers retain captured data in their own preallocated storage; one
callback may process multiple interrupts, and shared IRQs can invoke it when a device did not signal. An online driver with
an in-range IRQ is notified through ``OnInterruptRegistered()`` after its handler is registered; drivers must keep their
interrupts masked until then and check that hardware routing is available. Kernel dispatch is installed before device
services start. The e1000 driver unmasks its interrupts after registration only for legacy IRQs 1 through 15; it continues
polling if its IRQ is outside that range. Interrupt handler removal does not wait for callbacks already in progress, so
drivers must also coordinate shutdown before releasing resources. The PS/2 keyboard and mouse check the controller's output
source before reading their shared data port. Other architectures retain their direct
handler path until adapted. The PS/2 capture methods and selected dispatch and hardware access wrappers exclude
compiler-inserted safepoints, but this annotation is not transitive and the full interrupt call chain is not yet verified
GC-free. Scheduler-created x86 and x64 thread stacks are backed by physical pages before the thread runs, reducing the
risk of a stack page fault in interrupt context. The x86 page-fault handler's scratch virtual address is reserved during
startup rather than from within the handler. Startup verifies the physical allocator's boot arena and page-table memory are
identity mapped, and protects those mappings and the scratch address from ordinary remapping. This does not cover every boot
stack or prove that all interrupt-time code, data and fault-handler dependencies are mapped; a page fault can still occur in
interrupt context. Multicore GC safety is not established by this interface.

**Note**: ``ProcessInterrupt()`` maps the x86-family PIC vector range to device IRQ numbers. The vector mapping remains
architecture-specific.

Any questions?
==============

Kernel architecture and ownership boundaries
=============================================

BareMetal is a two-layer design. ``Mosa.Kernel.BareMetal`` contains architecture-neutral kernel policy and data
structures; ``Mosa.Kernel.BareMetal.x86``, ``x64``, ``ARM32``, and ``ARM64`` provide architecture-specific implementations.
The neutral project should not know which CPU registers or page-table format an architecture uses. Platform-specific code
is exposed through the static ``Platform`` facade and installed with ``[Plug]`` attributes.

A plug replaces a call in one assembly with an implementation in a platform assembly. This lets the runtime call
``Platform.PageTable.MapVirtualAddressToPhysical`` while the x86 project supplies ``PageTable.MapVirtualAddressToPhysical``.
The facade also deliberately provides conservative defaults for features that are not implemented. Those defaults make
a missing platform integration explicit instead of silently assuming hardware behavior.

The important ownership objects are:

- ``BootPageAllocator``: a bounded boot-only arena for page-sized tables and kernel setup structures.
- ``BootMemoryMap``: the merged firmware and platform memory map used by later page-frame setup.
- ``PageFrameAllocator``: tracks available physical 4 KiB pages with bitmaps.
- ``VirtualPageAllocator``: assigns kernel virtual addresses and maps them to physical pages.
- ``InitialGCMemory``: short-lived allocation for objects needed before the managed heap exists.
- ``GCMemory``: bump-style managed heap allocation backed by virtual and physical pages.
- ``VirtualMemoryAllocator``: kernel/manual allocation with a separate heap and size header.
- ``Scheduler``: processor-local thread dispatch and shared thread-slot state.
- ``GCSafePoint``: cooperative stop-the-world coordination for compiler safepoints.

Memory and address lifecycle
============================

Startup must establish memory ownership before it gives addresses to later subsystems. The boot-page allocator first
claims its fixed, aligned platform arena. The memory map merges Multiboot or platform ranges with kernel-owned regions.
The physical allocator reserves unavailable entries, marks available ranges, and then reserves kernel/boot data that must
never be returned to the page pool.

Virtual allocation in the neutral allocator is monotonic. It starts at a platform-specific address region and advances
by whole pages. Reservations use a spinlock with saved interrupt state; the interrupt-state hooks are implemented on x86,
while their default implementations do not provide protection on other platforms. The virtual allocator is therefore a
reservation mechanism, not yet a general virtual-memory manager. Virtual-page release is still incomplete. ``MapPhysical``
is deliberately strict: the caller must provide aligned input, and identity mapping reserves tracked physical pages unless
an existing physical region is already in use.

A normal managed allocation passes through ``GCMemory.AllocateMemory``. The caller size-aligns the object; the allocator
uses ``Interlocked`` protection around the active heap and heap-table updates, saving and restoring interrupt state through
the platform hooks (implemented on x86). If the remaining active heap is too small, the allocator creates a page-aligned
heap of at least 16 MiB, or larger for oversized requests. The allocation is cleared while the heap lock is held, so shared
heap pages are faulted in before another CPU allocates from them. This is a bump allocator, not a compacting collector:
abandoned tail space remains in the old heap.

Manual kernel allocation uses ``VirtualMemoryAllocator.AllocateMemory`` and stores a 32-bit size immediately before each
allocation for later heap maintenance. Its heap updates and initialization use a spinlock with saved platform interrupt
state, implemented on x86 and x64. Alignment must be a power of two no greater than a page (zero selects one-byte alignment).
Oversized requests receive a sufficiently large page-aligned heap. It does not implement free/reuse in the current design;
callers should therefore treat its allocated memory as long-lived unless a future reclamation implementation is added.

Interrupt and exception flow
============================

The x86 interrupt path starts at ``IDT.Setup``. The kernel constructs 256 IDT entries and an interrupt handler dispatch
method. Platform exceptions are decoded separately, while hardware IRQs are forwarded to ``InterruptManager`` and
``InterruptQueue``.

The x64 path installs a 256-entry, 16-byte IDT with a distinct compiler-generated stub for every vector. The stubs
normalize hardware error-code frames, preserve general-purpose and FXSAVE-managed state, and use ``IRETQ`` to return.
Exceptions are fatal; PIC interrupts (vectors 32-47) are dispatched through the registered handler and acknowledged,
and vectors 33-47 are also queued. Vector 250 reaches the registered unit-test handler and interrupt queue without a PIC
acknowledgment. Vector 255 is reserved for local-APIC spurious interrupts and returns without an acknowledgment. The
supported x64 Nova SMP path uses vector 247 for secondary local-APIC scheduler timers and vector 248 for acknowledged
TLB shootdowns, matching x86. Scheduler vectors 251-254 dispatch thread operations; the BSP dispatches the existing IRQ0
clock after its PIC EOI. AP timer calibration uses the ACPI I/O PM timer. Multicore GC safety is not supported.
TestWorld's opt-in UEFI probe checks software vectors 32, 47, 250 and 255, interrupt-state restoration, and two QEMU PIT IRQ0 deliveries including acknowledgment.
It also checks the APIC base MSR and full-width PAT MSR against the bundled QEMU/EDK2 configuration, without configuring APIC.
The Limine RSDP response is used to validate and inventory firmware MADT processor entries; the enabled count is exposed separately
from running processors. A read-only probe checks an existing APIC direct mapping's translation and PAT type without accessing
APIC MMIO. A bounded read-only walk of all present page-table leaves counts aliases and non-UC PAT types; bundled QEMU/EDK2
reports two aliases and two PAT conflicts, not necessarily different effective memory types. A separate read-only BSP MTRR
snapshot supports validated Intel variable ranges; the diagnostic's ``-IntelMtrrProbe`` expects type UC in bundled QEMU.
The optional AP MTRR probe compares each quarantined AP's xAPIC base, PAT and APIC-page MTRR type with the BSP; an injected
mismatch checks that subsequent APs are not released. An additional sequential AP register probe holds the mapping lock across
each AP's read and return, checks the BSP audit before and after, and verifies the AP's root, paging mode, memory types, ID and
version. It records SVR, priorities, ICR and timer/LINT routing state when the APIC supports those LVT entries; an injected ID
mismatch stops later releases. Audited APIC pages are protected against changes through the page-table and frame-release APIs,
but raw page-table writes and memory-type changes remain outside that protection. The separate opt-in IPI
probe requires that audit, temporarily enables a quiescent AP's local APIC, and sends two acknowledged IPIs before restoring
its SVR and containment IDT. A sender failure retains the shared IDT and mapping while the AP waits; it is not recoverable.
A separate QEMU probe delays interrupt acceptance until a shortened sender acknowledgement wait expires, then verifies delivery
while the AP remains in its managed wait. It does not simulate delayed bus delivery or recovery after the BSP stops.
This QEMU diagnostic does not establish general interrupt routing, AP scheduling, TLB shootdown, GC coordination or hardware safety.
A BSP-only audit proves the currently observed aliases UC only when the
Intel MTRR is UC, all PAT entries are valid, and at least one alias exists; other combinations remain inconclusive. The snapshots
do not prevent subsequent changes or establish APIC attachment. A separately gated single-BSP register probe holds the mapping lock,
requires a proven UC audit and no Limine SMP request, and reads APIC ID, version and spurious vector through the existing direct mapping.
It rechecks its BSP state after the reads but cannot exclude external firmware changes; it does not attach or configure APIC. The bundled
QEMU/EDK2 spurious register is ``0x10F``, not the ``0x1FF`` required by x86's existing attachment. Mapping updates are serialized and
virtual reservations skip present leaves, but there is no remote TLB shootdown or protection against raw page-table writes.
The diagnostic can check QEMU firmware CPU entries with ``-Processors``. When
``-SecondaryProcessors`` is also specified, the image includes a Limine SMP request and Limine starts and parks APs before kernel
entry. MOSA validates the response against the MADT and reports its parked count; this is Limine's report, not independent AP
acknowledgement. MOSA protects bootloader-reclaimable frames and mappings while the request is active, including large pages that
contain them. An additional experimental ``-ApQuarantine`` option releases APs sequentially to a native identity-checking trampoline,
which acknowledges and permanently halts each AP. The further ``-ApManagedProbe`` option briefly calls a nonallocating managed
identity check on each AP and verifies return to native parking; it does not enable general managed execution. The separate
``-ApParallelProbe`` waits until every released AP enters a managed barrier, then the BSP and APs update a shared atomic counter;
the exact total and return-to-quarantine acknowledgements are checked. An injected readiness failure stops later releases. The probe
permits overlapping AP execution but does not prove simultaneous increments, allocation, GC, hardware interrupts, or AP scheduling.
It can be combined with ``-ApInterruptProbe`` so APs execute the software interrupt after the entry barrier and restore their own IDTRs.
With ``-ApInterruptProbe``, each AP also enables SSE, checks its selector, loads the shared kernel IDT, executes software vector 255,
and restores its containment IDT. This is not a hardware IRQ or APIC/IPI test. A containment handler reports later exceptions;
the BSP checks prior acknowledgements before releasing each AP and once after startup, not continuously. A QEMU probe delivers a
software breakpoint after acknowledgement and verifies the next AP is not released. APs switch to private protected stacks;
Limine's original stacks, GDT and reclaimable memory remain retained. The IDT is undefined until the trampoline installs its
containment IDT, so early faults or NMIs are not contained. It does not schedule APs.
Separate fatal probes exercise the identity check and the actual frame and mapping guards.
The request is absent by default. Separate fatal-fault runs check a supervisor null-page read (vector 14, error 0) and unexpected vector 200. These probes do not validate physical
hardware or exception recovery. The checked-in x64 extended stubs remain required.

``InterruptManager`` first initializes the queue and the architecture's interrupt controller. It later receives a handler,
which is ``Startup.ProcessInterrupt`` during normal bare-metal startup. That function translates x86 interrupt vectors
into HAL IRQ numbers and calls ``HAL.ProcessInterrupt``. The HAL delegates to ``DeviceService.ProcessInterrupt``.

For software interrupts, the HAL and scheduler distinguish fixed vectors from device vectors. Clock interrupts are
acknowledged by the interrupt controller before scheduling runs, because a context switch may not return to the original
interrupt frame. The yield, termination and system-call vectors use separate software entries. On x86, vectors 248 and
249 are reserved for TLB shootdown and GC stop IPIs; vector 250 is the unit-test runner's software signal and reaches the
registered interrupt handler. Vector 255 is reserved for local-APIC spurious interrupts and performs no PIC or local-APIC
acknowledgment work.

The interrupt queue is a bounded FIFO of interrupt vectors. Its operations serialize across processors with local interrupts
disabled. The x86 and x64 deferred path coalesces duplicate queued vectors; after a vector is dequeued, a new interrupt can
queue it again even while its callback runs. The ordinary non-coalescing queue API still treats overflow as fatal. On x86 and
x64, the top half uses a snapshot of registered handlers and a worker runs deferred callbacks; registration changes do not
wait for callbacks already using a snapshot. Drivers must coordinate
stop and removal with in-flight callbacks. Other architectures retain the synchronous dispatch path and lack complete
IRQ-safe interrupt-state support. The PS/2 keyboard reads each scan code in the top half into a bounded queue with one
serialized producer and multiple serialized readers. The mouse top half captures complete three-byte packets into a bounded
single-producer queue; the deferred worker updates mouse state. Full queues drop new data and increment
``DroppedScanCodeCount`` or ``DroppedPacketCount`` (modulo 2^32); debug reporting runs in deferred context. A dropped mouse
packet loses its movement, but its latest button state is retained so a dropped release does not leave a button stuck.
Device IRQs currently use the BSP/PIC path, and general device-driver SMP and GC safety remain unresolved.

Scheduling and thread state
===========================

``Scheduler.Setup`` creates a processor slot array and one idle thread per processor slot. It then creates the idle threads
and leaves user thread slots empty. On x86, the slot count is one unless AP scheduling is enabled; otherwise it comes from
the parked x86 processor count. The BSP is always slot zero; each supported AP receives a subsequent slot. At scheduler
start the BSP publishes AP entry points and waits for every announced AP to join the scheduler before enabling dispatch;
APs service pending TLB shootdowns while waiting with interrupts disabled for that enable signal. A failed or stalled AP
startup invokes the fatal path instead of silently leaving threads assigned to an unavailable processor.

A thread has status, ID, stack top/bottom, saved interrupt stack state, tick count, sticky processor owner and GC parking
fields. Status transitions are atomic. ``FindEmptyThreadSlot`` claims a slot with an atomic compare-exchange before any
stack allocation. ``CreateThread`` rounds the requested stack size to pages, reserves the virtual pages and initializes a
saved x86 interrupt frame. The runnable status is published only after the stack frame exists.

``SchedulerDispatch.Select`` scans a bounded range in round-robin order. It refuses to select a thread already owned by
another processor and uses sticky processor ownership instead of work stealing or stack migration. Sleeping, terminating,
terminated, and empty threads are skipped. A processor that has no runnable user thread returns its private idle thread.
``CreateThreadOnProcessor`` assigns a scheduler slot before publishing a runnable thread. The caller must ensure that the
selected processor starts scheduling, or the thread will not run. Ordinary ``CreateThread`` chooses a least-loaded slot,
with secondary slots preferred over the BSP on ties; neither form supports migration.

``Scheduler.ParallelFor`` lazily creates a pinned worker per slot, including the BSP so a secondary caller can use it.
Workers sleep via scheduler requests when idle and are reused. The caller participates; nested or concurrent calls run
serially. An action failure stops further work assignment, waits for workers, and is rethrown on the caller. Wakeup IPIs,
thread migration, and core parking are not implemented. x86 processor entries reserve package, core, sibling and core-type
fields as unknown; unknown topology must not imply shared physical cores.

Clock interrupts save the current stack state and select the next thread. Yield and system-call entry do the same for their
own platform interrupt. Synchronous IPC publishes a request token before enqueueing; a service must complete that token with
``TryCompleteSystemCall``. Completion and the sleep transition serialize, so an early response is retained, and duplicate or
stale tokens cannot complete a later request. ``SystemCall.TryRegisterService`` atomically registers an ID and returns an endpoint
with non-blocking ``TryReceive``. ``TryClose`` unregisters that exact endpoint and cancels outstanding requests, including those
already delivered; a successful completion racing closure wins, while late completions fail. A new endpoint may register the same
ID. ``TrySend`` returns false for an absent or closed service, including a request cancelled by closure; a successful null response
still returns true. The compatibility ``Send`` returns null in either case. Services must arrange polling and explicitly close
on shutdown; blocking receive, deadlines and automatic recovery from service failure are not implemented.
The former slot-based ``SetSystemCallReturn`` and uncorrelated ``SignalSystemCall`` APIs have been removed. Callers must publish
the token from ``BeginSystemCall`` and wait for that same token with ``TryWaitSystemCall`` or ``WaitSystemCall``; a responder uses
``TryCompleteSystemCall`` or ``TryCancelSystemCall``. On x86 a yield requests a software scheduler interrupt; idle processors halt
until timer interrupts wake them.
Termination first marks the thread as terminating. A later scheduler interrupt on that processor marks it terminated only after
verifying that the interrupt frame is on a different thread's stack. On x86, each thread also tracks the number of distinct
monitors it owns; recursive entries count once, and a thread that exits holding a monitor retains that count. The count is a
transient observation during execution, but is stable after termination. On x86, ``CreateRecyclableThreadOnProcessor`` opts
into a separate slot category and returns an object identity. ``TryRecycleThread`` can replace that identity after termination
only when no monitors, active system call or GC park remain. The retired object remains distinct from its successor, repeated
recycling fails, and recyclable slots are never assigned to the slot-returning thread creation API. All threads use request-token
IPC. A successful recycle invalidates all pointers into the old stack: callers must ensure no code accesses that storage
through old pointers. The stack reservation is kept with the available slot and cleared before reuse; it
is not returned to the page or frame allocators. Each recycle allocates a new managed thread object, so it does not provide
unbounded execution without managed reclamation; multicore GC remains unsupported. Legacy thread slots and stacks remain
allocated for the lifetime of the kernel. Thread status and pointer fields are transient observations, not a stop-the-world
snapshot.

The x86 ``InterruptState`` helper can save and disable local maskable interrupts and restore the saved enable state in
nesting order. It does not prevent exceptions, NMIs, explicit yields, or execution on other processors. The x86 mapping and
allocator locks use it to prevent timer preemption while held. Interrupt-disabled waiters on these locks and on x86 monitors
also service pending shootdowns, so an owner does not wait on a masked IPI while holding a lock they need. The
platform-neutral interrupt state hooks are currently implemented only on x86. The x86 monitor tracks ownership and recursion
and yields on contention when interrupts are enabled, and x86 scheduler frames preserve x87 and SSE state. These mechanisms
do not establish that all kernel and device paths are safe under preemption.

Garbage collection and safepoints
=================================

BareMetal installs a cooperative safepoint mechanism for managed execution. The GC poll page is a reserved virtual page.
When a collection requests a stop, ``GCSafePoint.RequestStop`` makes that page inaccessible and changes the safepoint state
from idle to stopping. It rejects the request before changing the page if more than one scheduler slot exists, because the
current protocol cannot guarantee a cross-core stop. A compiler-inserted poll fault enters ``GCSafePoint.Park`` on a thread
that already has an interrupt context.

The parked thread records its fault frame, increments the parked-thread count and yields until the collection releases the
world. The collector then restores the poll page and releases the stop. On x86, poll-page updates and ordinary page mappings
serialize changes and wait for registered processors to acknowledge a non-global TLB flush. APs join under the same gate
only after installing their IDT and enabling their local APIC; parked APs flush before joining. A request can originate on
any registered processor, and contending requesters service pending invalidations while waiting. Delivery failure or a
bounded acknowledgement timeout invokes the kernel's fatal path rather than reporting success. This is not recovery: the
fatal path does not stop every processor, and a processor that holds interrupts disabled for too long or waits on a lock held
by the initiator can cause a timeout. Allocator, page-fault and monitor spin waits service pending shootdowns, but arbitrary
interrupt-disabled code is not guaranteed to do so. Raw page-table writes, global mappings and other architectures are
outside this guarantee. A separate GC-stop IPI does not establish a multicore stop. The current ranges and dynamic mapping
lifecycle are described in :doc:`baremetal-memory-map`.

This protocol has several strict boundaries:

- It has no safe allocation, lock or managed-memory operation in the fault handler.
- The collector must account for every started processor and thread that can execute managed code.
- The parked count is not yet a complete proof that all mutators, idle stacks and the collector coordinator are accounted for.
- Acknowledged x86 TLB invalidation does not establish that all mutators have stopped or that their roots were captured.
- Heap allocation is locked, but heap-list growth, object walking, collection and root discovery require a complete audited
  collection protocol before being called production-safe on multiple cores.

The GC is not yet a full concurrent or production stop-the-world collector. It is a foundation for protecting safepoints,
heap allocations and page polling while a separate collection implementation is developed.

Services and the HAL
====================

The HAL exposes virtual-memory, physical-memory, I/O, debug, interrupt and yielding operations to device-framework code.
It is also the stable bridge used when a driver should not depend directly on an architecture-specific kernel project.
``HardwareAbstractionLayer.GetPhysicalMemory`` maps requested device-memory ranges through the virtual-page allocator;
callers must use page-aligned addresses and sizes. The interrupt queue serializes producers and consumers with local interrupts
masked and coalesces duplicate pending vectors; waiters service pending TLB shootdowns. This does not make device drivers or
interrupt routing generally multicore-safe.

The ``ServiceManager`` owns long-lived background facilities. ``DeviceService`` discovers and initializes registered drivers.
``DiskDeviceService`` and ``PartitionService`` connect disks to partitions. ``ISADeviceService`` and
``PCIDeviceService`` provide bus-specific discovery. ``PCService`` owns PC power management. Services are stored centrally
and queried through their registry interfaces, so kernel startup and application code can retrieve devices by interface
rather than depending on a concrete device implementation.

After partition discovery, MOSA registers FAT partitions with ``FileManager``. The keyboard is then selected through
``DeviceService`` and wrapped in the korlib-facing ``Keyboard`` service. Failure to find a keyboard is currently fatal on
supported x86-family PCs; ARM and non-PC platforms may omit this boot requirement.

Multicore startup and runtime boundary
======================================

x86 processor discovery begins before paging in ``AcpiProcessorDiscovery``. It reads the Multiboot2 RSDP and MADT processor
entries, identifies an enabled xAPIC BSP and stores firmware flags outside the managed heap. Unsupported x2APIC entries,
high physical addresses and inconsistent local-APIC bases remain excluded from startup.

At boot memory setup, ``ProcessorTopology`` selects and reserves low-memory trampoline candidates only under a verified
Limine-owned Multiboot2 handoff. Each candidate receives a private handoff and stack. The trampoline enters protected mode,
validates paging and stack bounds, installs private exception state and then acknowledges a parked state to the BSP.
The BSP starts processors sequentially and stops after a failed acknowledgement or IPI timeout.

APs remain parked after initialization until the BSP starts its scheduler. The BSP then publishes a managed-entry address
to each acknowledged AP with a scheduler slot. Each AP validates its local
APIC attachment, loads the kernel IDT and initializes the kernel scheduler's per-processor state before dispatching.
x86 interrupt entry preserves x87, MMX, XMM and MXCSR state in a 16-byte aligned FXSAVE area below the existing general-purpose
frame. Normal return and scheduler dispatch restore it with FXRSTOR. New threads receive an empty x87 stack, zero XMM state
and default floating-point control registers. IRETD restores the saved interrupt flags without an intervening STI window.
AVX/XSAVE state is not supported. Each AP enables its own SSE/FXSAVE support before installing the kernel IDT.
Parked acknowledgements alone do not establish multicore scheduling, and startup failures are not recovered automatically.

The x64 runtime also exposes FXSAVE64 and FXRSTOR64 intrinsics using a 16-byte aligned 512-byte area. Their 64-bit image
includes XMM0-XMM15 and full-width x87 instruction and data pointers; it does not include AVX/XSAVE-managed state. These
intrinsics do not by themselves add extended-state preservation to the x64 interrupt or scheduler paths.

x86 monitors encode a stable scheduler thread-slot owner and recursion count in the object lock word. Contending managed
threads yield when interrupts are enabled, allowing a same-core owner to resume. Interrupt-disabled callers and pre-scheduler
callers still spin; they must not wait for an owner that cannot run. Exit by a different thread is rejected. This does not
implement monitor Wait/Pulse, timed acquisition, fairness or cancellation.

Before releasing managed APs, the BSP calibrates a divide-by-16 local APIC timer against a bounded 10-ms ACPI PM timer interval.
Firmware-owned unmasked timers are rejected. Each AP arms its own periodic timer on vector 247 before first dispatch.
The timer acknowledges its local APIC interrupt before scheduling, and wakes HLT-based idle threads. The BSP retains PIC
timer scheduling; global clock ticks remain BSP-based. The calibration assumes a common local APIC timer rate and is not
a heterogeneous-hardware guarantee. Timer wakeups bound idle dispatch latency; a dedicated immediate-wakeup IPI is not provided.

Current limitations include:

- Startup is enabled by default but restricted to the verified Limine/Multiboot2 x86 path; ``secondary-processors=0`` disables it.
- QEMU evidence does not establish firmware ownership or timing on arbitrary physical machines.
- IOAPIC routing and interrupt affinity are separate work.
- Device IRQs still follow the existing BSP/PIC-oriented path unless explicitly reworked.
- GC, device-service, and mapping stress remain required before production SMP guarantees.
- Late AP failures and raw PTE writes cannot be recovered by the startup protection logic.

The startup loop stops after several detected failures, but the reported online count reflects parked acknowledgements,
not confirmed managed scheduling. A timed-out AP may still be executing, so this is not a general recovery guarantee.

Debugging and validation workflow
=================================

Host xUnit tests cover allocation-policy decisions, scheduler dispatch ownership, trampoline selection, startup PTE
verification, and local-APIC register behavior. They use synthetic memory or host threads when a real CPU and firmware are
not required. They are fast and repeatable, but they do not prove hardware delivery or memory ordering.

QEMU scripts provide the guest-level evidence. Use the gate validation script for Limine startup and candidate ownership,
and the startup probe for timeout, missing-processor, mapping, NMI, protected-frame and APIC-destination cases:

.. code-block:: powershell

    powershell -NoProfile -ExecutionPolicy Bypass -File Diagnostics/DeveloperValidation/SecondaryProcessorGateValidation.ps1 -Optimization 2
    powershell -NoProfile -ExecutionPolicy Bypass -File Diagnostics/DeveloperValidation/SecondaryProcessorStartupProbe.ps1 -Optimization 2

The opt-in ``MulticoreLockStress.ps1`` test places one worker on every processor slot and verifies a distinct processor
mask while the workers use the same C# ``lock``. Workers on slots zero and one perform a coordinated handoff; the handoff
does not prove the second worker actually spun, since it may be delayed after announcing its intention. Each worker makes
10,000 protected updates. For N processors the required count is N * 10,000, the weighted sum is N * (N + 1) / 2 * 10,000,
and overlapping critical-section entries must be zero. Each worker also checks nested x86 interrupt-state save and restore,
allocates and releases two distinct physical frames, reserves two distinct virtual pages, faults in 16 private virtual pages,
and checks that reservation, allocation, release, and mapping preserve both enabled and disabled interrupt state. Workers
also rendezvous before first writes to 16 shared pages and verify all CPU words, unaligned physical-address translations,
and exactly one new physical frame per page. The x86 fault resolver serializes allocation and initializes new frames through a private scratch mapping before publishing
the shared PTE; an already-present page is reused rather than allocated and cleared again. Each worker
also allocates 64 retained managed arrays, verifies their zero initialization, distinct identities and byte patterns, and
checks allocation with interrupts enabled and disabled. This checks allocation, not multicore garbage collection. Each worker
also allocates 16 manual blocks at varying alignments and checks zero initialization, non-overlap, size headers, byte patterns,
and interrupt state. The startup heap-growth check includes a request larger than the default 16 MiB heap. Each processor
concurrently creates eight pinned threads; the test checks that they all run and terminate with distinct slots, IDs, and
non-overlapping stacks. It checks cross-core wakeups with distinct object and null system-call responses. It also performs
50 cooperative handoffs with a second thread pinned to each processor. Both threads install distinct x87/XMM register patterns
and floating-point control words, checking their preservation across ordinary interrupts and every cooperative handoff.
A separate per-CPU test yields while holding a recursive monitor, verifies that
a same-core contender lets its owner run, rejects non-owner Exit, and checks interrupt-disabled acquisition. Eight additional
handoffs per CPU spin without yielding and require hardware timer preemption, with at least eight observed local ticks;
both threads also verify their distinct raw floating-point/SIMD state across these timer-only switches.
The runner requires N to equal the requested QEMU CPU count; its
timeout fails the run if any worker cannot finish. Without experimental AP scheduling the test cannot pass.

.. code-block:: powershell

    powershell -NoProfile -ExecutionPolicy Bypass -File Diagnostics/DeveloperValidation/MulticoreLockStress.ps1 -Cores 2 -Optimization 2

For investigation only, ``-ExperimentalScheduler`` passes both boot options to the normal x86 kernel. Experimental
scheduling uses AP-local timer preemption and timer-driven idle wakeups. The mapping test covers acknowledged x86 TLB
invalidation, but these runs do not establish general device or GC safety. Its output must not be interpreted as production SMP acceptance.

.. code-block:: powershell

    powershell -NoProfile -ExecutionPolicy Bypass -File Diagnostics/DeveloperValidation/MulticoreLockStress.ps1 -Cores 2 -Optimization 2 -ExperimentalScheduler

For a direct kernel boot, build ``Mosa.BareMetal.TestWorld.x86`` and run the launcher with ``-cores`` and the secondary
processor boot option:

.. code-block:: powershell

    dotnet bin/Mosa.Tool.Launcher.Console.dll bin/Mosa.BareMetal.TestWorld.x86.dll -cores 4 -o2 -check -test -timeout 30 -bootoptions "serialdebug,secondary-processors=1"

The serial log should show MADT discovery, reserved candidates, sequential INIT/SIPI startup, parked acknowledgements and
TestWorld completion. AP scheduling begins when the BSP starts the scheduler. A missing log line is meaningful:
startup may have declined the configuration, or a later validation check may have stopped before IPI delivery.

And we're done! We hope you now understand how the **BareMetal** kernel works better. If you have any questions
regarding the content of this document, or even any other question, don't hesitate to join our
`Discord <https://discord.gg/tRNMn3npsv>`__ server! We'll happily answer your questions :D
