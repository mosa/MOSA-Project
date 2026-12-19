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

Secondary-processor startup on x86 is experimental and disabled by default. Use ``secondary-processors=1`` to request it (for example, ``-bootoptions "serialdebug,secondary-processors=1"``); the earlier ``experimental-secondary-processor-start=1`` option remains supported. Startup is limited to a validated Limine-named Multiboot2 handoff with candidate ownership and mapping checks; other bootloader identities fail closed. Under this scoped opt-in, QEMU boots start and park secondary processors. The startup path is not production-ready and does not enable managed scheduling on secondary processors.

When startup is requested, the kernel selects distinct low-memory candidates for enabled non-boot xAPIC processors, reserves them in the boot memory map, and checks their initial supervisor identity mappings. Selection stays above the bootstrap frame and both stack sentinel words placed above it by the x86 entry stub, including if they cross a page boundary. If a Multiboot ELF section tag is present, selection excludes ranges overlapping its allocated section addresses and rejects malformed section records. These addresses need not establish the loaded image's complete physical bounds, and the tag may be absent, so this is not an ownership proof. Selection may stop if there are insufficient suitable pages or boot-map entries; if the first page cannot be reserved, no candidate is retained. After page-table initialization, ordinary mapping operations reject attempts to unmap or remap a candidate or create a present alias; repeated identity mappings preserve its supervisor permissions. The gated startup path is wired to use each processor's own candidate and to stop after a failed attempt; the IPI helper checks the destination's vector and mapping. Both the startup loop and the IPI helper reject xAPIC destination ``0xFF``, which denotes a physical broadcast rather than a single processor. The reservations do not enable startup in the normal kernel.

Limine-scoped opt-in QEMU boots reached parked acknowledgements for one, three and seven secondary processors on two-, four- and eight-CPU TestWorld boots, respectively. After scheduler setup, each acknowledged AP receives a post-boot managed-entry address and enters the per-CPU scheduler instead of remaining parked indefinitely. Two- and four-CPU TestWorld smoke boots confirmed the managed-entry path. Shared physical/virtual allocation and page-table mapping are serialized, fixed-vector APIC TLB shootdowns invalidate translations on online APs, processor-count reporting uses the online x86 core count, and GC stop accounting includes every started scheduler processor. In a separate test-only build, substituting an absent APIC ID caused an acknowledgement failure and stopped further attempts. Unsupported physical xAPIC destination IDs are skipped without sending IPIs to them, allowing later valid processors to start. TestWorld passed afterward. These experiments do not validate arbitrary bootloader ownership, physical hardware, IOAPIC routing, long-running GC stress, or late-start recovery.

Before copying the trampoline or sending an IPI, the gated path verifies the current page directory and each page of the page tables, handoff and private stack are present, writable identity mappings with default page-table cache attributes. It scans present page mappings for existing aliases of the trampoline, handoff, stack, page directory and page tables, rejecting unsupported page-directory entries. It records the handoff and stack in the processor inventory and protects their pages, the page directory and page-table pages against ordinary unmapping, remapping and new aliases. The frame allocator also rejects releases overlapping trampoline candidates or registered startup resources, including the directory and tables. These protections remain after acknowledgement or timeout; repeated identity mappings preserve existing entries. The scan is a point-in-time check and the guards do not prevent raw page-table writes, prove initial ownership or allocator concurrency, or verify MTRRs. The handoff is published before startup with a locked x86 compare-exchange on its aligned status field. The boot processor polls the same field with locked reads, while the assembly trampoline writes its acknowledgement before parking. This provides ordering for the tested x86 handoff but does not establish ownership or complete lifetime of its memory.

After entering protected mode and validating the handoff's stack bounds, the trampoline installs a private stack and a 256-entry IDT within its own page before enabling paging. It checks the secondary's CPUID for MSR and local-APIC support, requires an enabled xAPIC with the handoff's physical base, and, when PAT is supported, requires the APIC mapping's PAT entry 3 to be uncacheable. It rejects PAE mode before loading the non-PAE page directory. An isolated QEMU test rejects a mismatched APIC base even when a usable APIC alias is mapped there. These checks do not establish all processor, paging or MTRR requirements. All IDT vectors mark the handoff as failed and halt that processor; the handler is containment, not recovery. The boot processor checks acknowledged handoffs after each startup and again before sending the next IPI; a reported failure stops further attempts and is excluded from the observed parked count. These are point-in-time checks, not continuous monitoring after startup. An isolated QEMU probe exercises a page fault and an NMI delivered after parking. Real-mode and early protected-mode execution before IDT installation are not protected, and stack and page-table lifetime must still be established.

The gated startup path uses PIT channel 2 for nominal 10 ms INIT and 200 microsecond SIPI delays, 10 ms IPI delivery waits and a two-interval nominal 100 ms acknowledgement deadline. Before each startup attempt it requires a complete 200 microsecond timer interval, rejecting a busy or stalled timer before allocating resources or sending an IPI. A separate bounded poll count detects a stalled timer and may stop early; any later failure stops startup without reusing the attempted processor's resources. The timer refuses to start while the speaker or its channel gate is enabled. It reprograms channel 2 and does not restore its previous mode or count, so exclusive early-boot use must be established before startup is enabled. Preflight cannot prevent later timer failure or prove physical hardware timing.

The boot processor's local APIC attachment preserves firmware settings and accepts masked LINT entries or the observed QEMU ExtINT/NMI routing; unsupported unmasked settings are rejected. The attachment rechecks the captured routing before an IPI, but this is not a general firmware interrupt-routing guarantee.

Before enabling the trampoline, the supported boot path must establish that its complete page is exclusively available to the kernel and remains reserved while any secondary processor could use it. In addition to an unambiguous available firmware map entry and the existing BDA/EBDA and Multiboot exclusions, that requires verified bounds for the loaded kernel image, boot processor stack, bootloader and firmware data, and all allocator-owned memory. The page must remain identity-mapped with the required permissions and memory type; the ordinary mapping guard alone does not establish that lifetime. A timeout does not prove a processor has stopped: the trampoline, handoff and private stack must not be reused until access is demonstrably impossible. These requirements are not yet established by the current candidate scanner.

The PowerShell script ``Tests/Test-Harness-Tools/DeveloperValidation/SecondaryProcessorGateValidation.ps1`` builds and boots x86 TestWorld in QEMU to check default-off and Limine-scoped opt-in startup, including parked acknowledgements and distinct candidate reservations and mappings with up to eight virtual CPUs. It also verifies that a configured bootstrap stack whose sentinel words cross the highest candidate page causes that page to be rejected. ``Tests/Test-Harness-Tools/DeveloperValidation/PitTimerValidation.ps1`` boots a separate test image that measures the production timer helper's 10 ms, 200 microsecond and 50 ms intervals against PIT channel 0, checks a busy-channel rejection, and then runs TestWorld. Pass ``-OutputRoot`` to either script to isolate its build and runtime artifacts. Host-side tests in ``Mosa.Kernel.BareMetal.xUnit`` exercise the candidate selector, Multiboot parser and APIC attachment logic with synthetic memory and registers. Those tests do not prove complete ownership, actual firmware routing, hardware IPI delivery or processor startup.

``Tests/Test-Harness-Tools/DeveloperValidation/SecondaryProcessorStartupProbe.ps1`` reproduces the QEMU-only startup and missing-processor experiments. It builds test-only kernel variants while retaining the production Limine-scoped ownership gate in a uniquely named isolated output directory, never in the normal build output. Separate test-only builds inject a parked failure status or send an NMI to a parked secondary, and check that a busy startup timer, invalid stack or page-table mapping, or an existing stack alias prevents an IPI; modified test state is restored before the rest of the boot where applicable. The NMI test uses test-only raw APIC writes and waits for the trampoline's failure status before checking that later startup stops. Further test-only boots check identity-map retries, deliberate conflicting mappings, and protected frame releases, including after a parked acknowledgement or timeout. The release probes also verify that an unrelated allocated frame can still be released. It also checks that two busy threads on the boot processor observe one another's progress through timer preemption after an eight-CPU startup and after failure paths. It does not run managed code on the parked secondary processors. Its results do not justify enabling managed execution on APs or expanding the supported bootloader/hardware contract. The script accepts ``-Optimization`` and ``-OutputRoot``; it reports the directory containing its artifacts.

The separate ``Tests/Test-Harness-Tools/X86SecondaryProcessorProbe/Run.ps1`` starts the preassembled kernel trampoline on a QEMU secondary processor with a disposable handoff and identity-mapped page tables, including an intentional page fault. It also assembles disposable test-only trampoline variants to simulate an absent APIC feature, non-uncacheable PAT entry, x2APIC mode, and PAE mode on the secondary; these are injected register results, not tests of those hardware configurations. ``RunMulti.ps1`` uses distinct trampoline pages and handoffs to start three secondaries in four-CPU QEMU, checks missing-processor cases, holds one secondary until another has acknowledged, and sends an NMI to a parked secondary while checking the others remain parked. Its isolated PIC test also observes timer interrupts during INIT/SIPI without changing the boot processor's local APIC SVR or LINT registers. These are not MOSA kernel boots and do not establish the ownership, kernel interrupt routing, early-transition NMI safety, or resource-lifetime prerequisites above.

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
slot zero and map supported firmware xAPIC entries to additional slots. These are storage slots, not a count of
processors executing managed code.

Dispatch scans user slots in bounded round-robin order, falling back to the calling processor's idle thread.
An atomic first-dispatch claim pins a thread to one processor for its lifetime. This deliberately avoids migration:
another processor cannot resume its saved stack while the original processor is still switching away from it.
Thread creation atomically reserves a non-idle slot, initializes the stack/context and unique ID, then atomically
publishes runnable status. Stack sizes are expressed in bytes and rounded up to pages. Slots and stacks are not
recycled until safe reclamation exists; exhaustion is reported as a fatal error rather than overwriting an idle thread.
The interrupt dispatch path does not allocate or hold locks across a context switch.

Managed execution remains BSP-only. Private scheduler state and dispatch claims do not establish allocator,
interrupt, GC or TLB-shootdown safety. Secondary processors still park in the assembly trampoline, and processor-count
reporting remains one. Host tests in ``Mosa.Kernel.BareMetal.xUnit`` exercise concurrent dispatch claims;
the QEMU scheduler probe checks exact stack sizes, unique IDs, sixteen returning workers and two preempted BSP threads
on one-, four- and eight-CPU boots.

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

    InterruptManager.SetHandler(ProcessInterrupt);
    Platform.Interrupt.Enable();

Finally, we arrive at the last bit of initialization code. And fortunately for us, it's not very complicated: it sets
the CPU's interrupt handler to one defined in the same ``Startup`` class (whose sole purpose is to redirect the
interrupts to the **HAL** if they're coming from a device), and enable interrupts (on x86 for example, this would
execute the ``sti`` instruction).

**Note**: A limitation of this ``ProcessInterrupt()`` method is it's **x86 specific**. This is because it checks if the
interrupt is within a specific range of interrupts, which is specific to x86. With the ever growing support for ARM in
MOSA, this limitation eventually ought to be surpassed, but for now, it is what it is.

Any questions?
==============

And we're done! We hope you now understand how the **BareMetal** kernel works better. If you have any questions
regarding the content of this document, or even any other question, don't hesitate to join our
`Discord <https://discord.gg/tRNMn3npsv>`__ server! We'll happily answer your questions :D
