// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;

namespace Mosa.Kernel.BareMetal;

public static class SchedulerLockStressProbe
{
    private const int Iterations = 10000;
    private static readonly object gate = new();
    private static int active;
    private static int overlaps;
    private static int count;
    private static int sum;
    private static int mask;
    private static int completed;

    public static void Prepare()
    {
        var slots = Scheduler.ProcessorSlotCount;
        if (slots < 2 || slots > 8)
        {
            Debug.WriteLine("##FAIL## lock stress requires 2 to 8 processors");
            Debug.Fatal();
        }

        VerifyFrameReservationAccounting();
        VerifyManagedHeapGrowth();
        for (var slot = 0; slot < slots; slot++)
            Scheduler.CreateThreadOnProcessor(Worker, slot, "lock stress worker");

        Scheduler.CreateThreadOnProcessor(Coordinate, 0, "lock stress validation");
    }

    public static void VerifyManagedHeapGrowth()
    {
        var previousHeapCount = GCMemory.HeapCount;
        var data = new byte[0x1001000];
        data[0] = 0x35;
        data[data.Length - 1] = 0xC7;
        if (GCMemory.HeapCount <= previousHeapCount || data[0] != 0x35 || data[data.Length - 1] != 0xC7)
        {
            Debug.WriteLine("##FAIL## managed heap growth");
            Debug.Fatal();
        }
        Debug.WriteLine("gc.heap_growth passed");
    }

    public static void VerifyFrameReservationAccounting()
    {
        var allocation = PageFrameAllocator.Allocate();
        var reserved = PageFrameAllocator.Allocate();
        var allocatedPage = PageFrameAllocator.ConvertToPageNumber(allocation);
        var reservedPage = PageFrameAllocator.ConvertToPageNumber(reserved);
        PageFrameAllocator.Release(reserved, 1);
        var free = PageFrameAllocator.FreePages;
        var used = PageFrameAllocator.UsedPages;
        PageFrameAllocator.ReservePages(allocatedPage, 1);
        PageFrameAllocator.ReservePages(reservedPage, 1);
        var firstReservationValid = PageFrameAllocator.FreePages == free - 1 && PageFrameAllocator.UsedPages == used;
        PageFrameAllocator.ReservePages(allocatedPage, 1);
        PageFrameAllocator.ReservePages(reservedPage, 1);
        var secondReservationValid = PageFrameAllocator.FreePages == free - 1 && PageFrameAllocator.UsedPages == used;
        PageFrameAllocator.Release(allocation, 1);
        if (!firstReservationValid || !secondReservationValid || PageFrameAllocator.FreePages != free ||
            PageFrameAllocator.UsedPages != used - 1)
        {
            Debug.WriteLine("##FAIL## page-frame reservation accounting");
            Debug.Fatal();
        }
        Debug.WriteLine("page_frame.reservation_accounting passed");
    }

    private static void Worker()
    {
        var slot = Platform.Scheduler.GetProcessorIndex();
        for (var iteration = 0; iteration < Iterations; iteration++)
        {
            lock (gate)
            {
                if (Interlocked.Increment(ref active) != 1)
                    Interlocked.Increment(ref overlaps);

                count++;
                sum += slot + 1;
                mask |= 1 << slot;
                Interlocked.Decrement(ref active);
            }

            if ((iteration & 255) == 0)
                Platform.Scheduler.Yield();
        }

        Interlocked.Increment(ref completed);
    }

    private static void Coordinate()
    {
        var slots = Scheduler.ProcessorSlotCount;
        while (Interlocked.CompareExchange(ref completed, 0, 0) != slots)
            Platform.Scheduler.Yield();

        if (count != slots * Iterations || sum != slots * (slots + 1) / 2 * Iterations ||
            mask != (1 << slots) - 1 || overlaps != 0)
        {
            Debug.WriteLine("##FAIL## lock stress count=" + count + " sum=" + sum + " mask=" + mask + " overlaps=" + overlaps);
            Debug.Fatal();
        }

        VerifyUnmapCounters(slots);
        Debug.WriteLine("scheduler.lock_stress passed slots=" + slots + " count=" + count + " overlaps=" + overlaps);
        Debug.WriteLine("##PASS##");
    }

    private static void VerifyUnmapCounters(int slots)
    {
        var counters = Platform.PageTable.GetTlbShootdownCounters();
        if (counters == null || counters.ProcessorCount != slots)
            Debug.Fatal();

        var requests = new uint[slots];
        var acknowledgements = new uint[slots];
        var page = VirtualPageAllocator.ReservePage();
        var physical = PageFrameAllocator.Allocate();
        if (physical.IsNull)
            Debug.Fatal();

        PageTable.MapVirtualAddressToPhysical(page, physical);
        for (var slot = 0; slot < slots; slot++)
        {
            requests[slot] = counters.GetRequests(slot, TlbShootdownOperation.Protect);
            acknowledgements[slot] = counters.GetAcknowledgements(slot, TlbShootdownOperation.Protect);
        }

        var aliases = new ulong[64];
        var tooSmall = new ulong[1];
        page.Store32(0, 0x1234ABCD);
        if (PageTable.SetPageAccessible(page + 1, false) || !PageTable.SetPageAccessible(page, false) ||
            PageTable.SetPageAccessible(page, false) || !PageTable.GetPhysicalAddressFromVirtual(page).IsNull)
        {
            Debug.WriteLine("##FAIL## explicit page protection operation");
            Debug.Fatal();
        }
        var direct = Platform.GetVirtualAddressFromPhysical(physical);
        var valid = PageTable.TryGetPhysicalAliases(physical, aliases, out var aliasCount);
        var foundProtected = false;
        var foundDirect = false;
        for (var index = 0; index < aliasCount; index++)
        {
            foundProtected |= aliases[index] == page.ToUInt64();
            foundDirect |= aliases[index] == direct.ToUInt64();
        }
        valid &= foundProtected && foundDirect &&
            !PageTable.TryGetPhysicalAliases(physical, tooSmall, out var incompleteCount) && incompleteCount == 0 &&
            !PageTable.TryGetPhysicalAliases(physical + 1, aliases, out var invalidCount) && invalidCount == 0;
        if (!PageTable.SetPageAccessible(page, true) || PageTable.SetPageAccessible(page, true) ||
            PageTable.GetPhysicalAddressFromVirtual(page) != physical || page.Load32() != 0x1234ABCD || !valid)
        {
            Debug.WriteLine("##FAIL## physical alias snapshot or protection restoration");
            Debug.Fatal();
        }
        Debug.WriteLine("x64.alias_snapshot passed");
        for (var slot = 0; slot < slots; slot++)
        {
            if (counters.GetRequests(slot, TlbShootdownOperation.Protect) != unchecked(requests[slot] + 2) ||
                counters.GetAcknowledgements(slot, TlbShootdownOperation.Protect) != unchecked(acknowledgements[slot] + 2))
            {
                Debug.WriteLine("##FAIL## protection shootdown counter mismatch");
                Debug.Fatal();
            }
            Debug.WriteLineM1("I", "memory", "tlb.protect_confirmed", "slot", (ulong)slot);
            Debug.WriteLineM1("I", "memory", "tlb.protect_requests", "slot", (ulong)slot, "count", counters.GetRequests(slot, TlbShootdownOperation.Protect));
            Debug.WriteLineM1("I", "memory", "tlb.protect_acknowledgements", "slot", (ulong)slot, "count", counters.GetAcknowledgements(slot, TlbShootdownOperation.Protect));
            requests[slot] = counters.GetRequests(slot, TlbShootdownOperation.Unmap);
            acknowledgements[slot] = counters.GetAcknowledgements(slot, TlbShootdownOperation.Unmap);
        }

        PageTable.MapVirtualAddressToPhysical(page, Mosa.Runtime.Pointer.Zero, false);
        for (var slot = 0; slot < slots; slot++)
        {
            if (counters.GetRequests(slot, TlbShootdownOperation.Unmap) != unchecked(requests[slot] + 1) ||
                counters.GetAcknowledgements(slot, TlbShootdownOperation.Unmap) != unchecked(acknowledgements[slot] + 1))
            {
                Debug.WriteLine("##FAIL## unmap shootdown counter mismatch");
                Debug.Fatal();
            }

            Debug.WriteLineM1("I", "memory", "tlb.unmap_confirmed", "round", 1, "slot", (ulong)slot);
            Debug.WriteLineM1("I", "memory", "tlb.unmap_requests", "slot", (ulong)slot, "count", counters.GetRequests(slot, TlbShootdownOperation.Unmap));
            Debug.WriteLineM1("I", "memory", "tlb.unmap_acknowledgements", "slot", (ulong)slot, "count", counters.GetAcknowledgements(slot, TlbShootdownOperation.Unmap));
        }

        PageFrameAllocator.Release(physical, 1);
    }
}
