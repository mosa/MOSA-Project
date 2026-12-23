***************************
BareMetal memory and paging
***************************

This describes the current BareMetal implementation, primarily **x86**, not a promised ABI or a fixed map of every
machine. Addresses below are hexadecimal, ranges are half-open (the end is excluded), and pages are 4 KiB. Physical
RAM, firmware reservations, the loaded kernel and device addresses depend on the bootloader and machine. A virtual
address and a physical address are distinct even when an identity mapping makes their numeric values equal.

Boot-time physical inventory
============================

On x86, the Multiboot2 memory map supplies available and reserved ranges. ``BootMemoryMap`` also records the
platform's boot arena, initial object pool and any reserved AP trampoline pages. Its physical-memory end is derived from
Multiboot's upper-memory value; the frame allocator tracks pages only below that end. This is an implementation limit,
not a claim that every address below it is RAM. Available regions are rounded inward to complete pages; reserved regions
are rounded outward and override available regions. The allocator also reserves the first 24 MiB. The kernel currently
assumes this covers its initial stack and image; it does not derive complete image bounds from the loaded sections.

The x86 platform currently specifies these physical ranges:

.. list-table::
   :header-rows: 1

   * - Range
     - Size
     - Purpose
   * - ``[0x00000000, 0x01800000)``
     - 24 MiB
     - Reserved by the frame allocator.
   * - ``[0x02FF0000, 0x03000000)``
     - 64 KiB
     - Boot-page arena: metadata pages and bitmaps.
   * - ``[0x03000000, 0x04000000)``
     - 16 MiB
     - Initial object-allocation pool.
   * - Firmware-reported ranges
     - Machine-dependent
     - Available RAM and reserved firmware regions.
   * - AP trampoline candidates
     - One page per AP
     - Selected below 1 MiB and reserved when available.
   * - Local APIC
     - Firmware-dependent
     - MMIO page, if the mapping is validated.

The boot arena must be page-aligned and acceptable to the Multiboot handoff; exhaustion is fatal. The initial object
pool is a separate bounded bump allocator. The frame allocator uses boot-arena pages for its bitmap and index; allocating,
reserving and releasing frames changes that bitmap. Releasing a frame does **not** by itself unmap virtual aliases, so a
caller must remove mappings and complete required TLB invalidations before reuse. Startup page tables, registered AP
stacks, handoffs and trampoline pages are protected against ordinary frame release and conflicting mappings.

Initial x86 virtual map
=======================

The kernel allocates one page directory and 1,024 page-table pages, initializes the page directory, and enables non-PAE
paging. It initially identity-maps the first 128 MiB, plus the page-directory and page-table pages wherever those were
allocated. The low identity mapping is not a statement that all addresses there are usable RAM. The local APIC page is
identity-mapped separately, with cache-disable and write-through attributes, only after validation. The page containing
``0x1000`` is the GC polling page; it starts identity-mapped and may be made non-present by the safepoint protocol.
Trampoline candidates are made supervisor-only. Other initial identity entries use the ordinary writable/user flags.

The following summarizes intended use, not a fully reserved virtual-address ownership map:

.. list-table::
   :header-rows: 1

   * - Virtual range
     - Current behavior
   * - ``[0, 0x08000000)``
     - Initially identity-mapped, including the boot arena and initial pool.
   * - Page tables and directory
     - Identity-mapped at dynamically allocated physical addresses.
   * - ``[0x40000000, 0xF0000000)``
     - Monotonic virtual-page reservation arena; initially mostly unmapped.
   * - ``[0xF0000000, 0x100000000)``
     - Excluded from the ordinary reservation arena; may contain validated APIC MMIO.

The normal page-fault handler treats faults below ``0x20000`` as null-pointer errors and rejects faults at or above
``0xF0000000``. It separately recognizes the GC polling fault. Protection violations and reserved-bit faults are not
handled as demand allocation. These are fault-handler boundaries, not claims that every address within the remaining
range has been reserved by an allocator.

How the map changes
===================

* ``VirtualPageAllocator.ReservePages`` advances a shared cursor starting at 1 GiB. Reserving address space alone does
  not allocate frames or install mappings. ``Release`` takes a fatal path because reservation release is unsupported;
  reservations are not recycled, unmapped, or freed by it.
* The managed heap and manual kernel heap reserve virtual extents on demand, initially in 16 MiB chunks; larger requests
  can require larger extents. They initialize allocations before publishing their use. Their physical backing is populated
  as pages are touched; an allocation is not necessarily physically contiguous.
* On an x86 non-present fault, the kernel serializes page-table changes, allocates a frame, zeroes it through a temporary
  scratch mapping, and only then publishes the faulting page. A second fault on an already published page reloads its local
  translations and uses the existing frame. The fault handler currently accepts eligible addresses beyond just explicitly
  reserved extents, so it is not an address-space access-control policy.
* Explicit mapping can replace or remove a page-table entry. On experimental x86 SMP, ordinary mapping changes and GC
  poll-page updates flush the initiating CPU and wait for acknowledgments from registered managed CPUs. Parked APs flush
  before joining. The current bounded failure path is fatal and does not provide whole-system recovery. This mechanism
  covers non-global translations through these APIs, not arbitrary page-table writes or multicore garbage collection.
* The frame allocator uses a fatal path when no suitable contiguous extent is available; it does not recover the allocation
  or stop other CPUs. Exhaustion is not a supported multicore recovery mechanism.
* ``MapPhysical`` reserves tracked physical frames and either maps them at their physical address or allocates a virtual
  extent and maps them there. Device and firmware mappings and cache attributes must still be handled correctly by the
  caller and platform; ordinary mapping alone is not a general MMIO cache-policy manager.

Inspecting a running configuration
==================================

Enable ``serialdebug`` to see the imported boot-memory entries, initial frame/page-table addresses, AP candidates and
relevant startup diagnostics. These values are snapshots: the frame bitmap, virtual reservation cursor, page-table
entries, heap extents and translations can change after boot. ``PageTable.GetPhysicalAddressFromVirtual`` on x86 reads
an individual present PTE; it is not a synchronized whole-system snapshot and zero is also used to represent no mapping.

Other architectures
===================

ARM32 currently supplies a platform fallback describing 1 GiB of physical memory and reserves physical pages directly
for its virtual-page allocator; the page-table hooks are not wired into the common path.

The x64 platform uses Limine's page tables and supports explicit page mappings. With the experimental x64 SMP scheduler,
changes through its mapping API invalidate the affected page on registered processors and wait for acknowledgments;
this also invalidates global translations. A joining processor flushes its translations before registering. This does not
cover arbitrary page-table writes or establish general SMP or physical-hardware safety. See :doc:`a-dive-into-baremetal`
for startup and scheduler limitations.
