// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Kernel.BareMetal;
using Mosa.Runtime;
using Mosa.Runtime.x86;

namespace Mosa.Tests.MulticoreLockStress;

public static class Program
{
    private const int Iterations = 10000;
    private const int MaximumProcessors = 8;
    private const uint PagesPerProcessor = 16;

    private static readonly object Gate = new();
    private static Pointer faultPages;
    private static int faultPagesWritten;
    private static int faultPagesVerified;
    private static int processorCount;
    private static int processorMask;
    private static int ready;
    private static int finished;
    private static int count;
    private static int sum;
    private static int insideLock;
    private static int overlaps;
    private static int gateHeld;
    private static int secondAttempting;
    private static int handoffComplete;
    private static int interruptStateVerified;

    public static void Main()
    {
        Mosa.BareMetal.TestWorld.x86.Boot.ForceInclude();
        VerifyHeapGrowth();
        processorCount = Platform.Scheduler.GetProcessorSlotCount();
        if (processorCount < 2 || processorCount > MaximumProcessors)
        {
            Debug.WriteLine("##FAIL## unsupported processor count");
            Debug.Fatal();
        }
        faultPages = VirtualPageAllocator.ReservePages((uint)processorCount * PagesPerProcessor);
        for (var processor = 0; processor < processorCount; processor++)
            Scheduler.CreateThreadOnProcessor(Worker, processor);
        Scheduler.Start();
        Debug.WriteLine("##FAIL## scheduler returned");
        Debug.Fatal();
    }

    private static void VerifyHeapGrowth()
    {
        const uint size = 0x800000;
        var first = VirtualMemoryAllocator.AllocateMemory(size, 4);
        first.Address.Store32(0, 0x11111111);
        first.Address.Store32(size - 4, 0x22222222);
        var second = VirtualMemoryAllocator.AllocateMemory(size, 4);
        second.Address.Store32(0, 0x33333333);
        second.Address.Store32(size - 4, 0x44444444);
        var third = VirtualMemoryAllocator.AllocateMemory(size, 4);
        third.Address.Store32(0, 0x55555555);
        third.Address.Store32(size - 4, 0x66666666);
        var firstAddress = first.Address.ToUInt32();
        var secondAddress = second.Address.ToUInt32();
        var thirdAddress = third.Address.ToUInt32();
        if ((firstAddress & 3) != 0 || (secondAddress & 3) != 0 || (thirdAddress & 3) != 0 ||
            thirdAddress > uint.MaxValue - size || secondAddress <= firstAddress || thirdAddress <= secondAddress ||
            secondAddress - firstAddress < size + 4 || thirdAddress - secondAddress < size + 4 ||
            first.Address.Load32(-4) != size || second.Address.Load32(-4) != size ||
            third.Address.Load32(-4) != size || first.Address.Load32(0) != 0x11111111 ||
            first.Address.Load32(size - 4) != 0x22222222 || second.Address.Load32(0) != 0x33333333 ||
            second.Address.Load32(size - 4) != 0x44444444 || third.Address.Load32(0) != 0x55555555 ||
            third.Address.Load32(size - 4) != 0x66666666)
        {
            Debug.WriteLine("##FAIL## manual heap growth");
            Debug.Fatal();
        }
        Debug.WriteLine("Multicore lock stress: manual heap growth verified");
    }

    private static void Worker()
    {
        var processor = Platform.Scheduler.GetProcessorIndex();
        if (processor < 0 || processor >= processorCount)
        {
            Debug.WriteLine("##FAIL## invalid worker processor");
            Debug.Fatal();
        }

        var bit = 1 << processor;
        while (true)
        {
            var observed = Interlocked.CompareExchange(ref processorMask, 0, 0);
            if ((observed & bit) != 0)
            {
                Debug.WriteLine("##FAIL## duplicate worker processor");
                Debug.Fatal();
            }
            if (Interlocked.CompareExchange(ref processorMask, observed | bit, observed) == observed)
                break;
        }

        Interlocked.Increment(ref ready);
        while (Interlocked.CompareExchange(ref ready, 0, 0) != processorCount)
        {
        }

        if (!VerifyInterruptState())
        {
            Debug.WriteLine("##FAIL## interrupt state restoration");
            Debug.Fatal();
        }
        Interlocked.Increment(ref interruptStateVerified);
        VerifyFaultPages(processor);

        if (processor == 0)
        {
            lock (Gate)
            {
                Interlocked.Exchange(ref gateHeld, 1);
                while (Interlocked.CompareExchange(ref secondAttempting, 0, 0) == 0)
                {
                }
            }
        }
        else if (processor == 1)
        {
            while (Interlocked.CompareExchange(ref gateHeld, 0, 0) == 0)
            {
            }
            Interlocked.Exchange(ref secondAttempting, 1);
            lock (Gate)
            {
                Interlocked.Exchange(ref handoffComplete, 1);
            }
        }

        for (var iteration = 0; iteration < Iterations; iteration++)
        {
            lock (Gate)
            {
                if (Interlocked.Increment(ref insideLock) != 1)
                    Interlocked.Increment(ref overlaps);
                count++;
                sum += processor + 1;
                Interlocked.Decrement(ref insideLock);
            }
        }

        if (Interlocked.Increment(ref finished) != processorCount)
            return;

        var expectedMask = (1 << processorCount) - 1;
        var expectedCount = processorCount * Iterations;
        var expectedSum = processorCount * (processorCount + 1) / 2 * Iterations;
        Debug.WriteLine("Multicore lock stress: processors: ", (ulong)processorCount);
        Debug.WriteLine("Multicore lock stress: processor mask: ", (ulong)processorMask);
        Debug.WriteLine("Multicore lock stress: count: ", (ulong)count);
        Debug.WriteLine("Multicore lock stress: sum: ", (ulong)sum);
        Debug.WriteLine("Multicore lock stress: overlaps: ", (ulong)overlaps);
        if (Interlocked.CompareExchange(ref handoffComplete, 0, 0) != 1 ||
            Interlocked.CompareExchange(ref interruptStateVerified, 0, 0) != processorCount ||
            Interlocked.CompareExchange(ref faultPagesVerified, 0, 0) != processorCount || processorMask != expectedMask ||
            count != expectedCount || sum != expectedSum || overlaps != 0)
        {
            Debug.WriteLine("##FAIL## multicore lock stress");
            Debug.Fatal();
        }

        Debug.WriteLine("Multicore lock stress: concurrent page faults verified");
        Debug.WriteLine("Multicore lock stress: interrupt state verified");
        Debug.WriteLine("Multicore lock stress: coordinated handoff completed");
        Debug.WriteLine("Multicore lock stress: all processor slots verified");
        Debug.WriteLine("##PASS##");
    }

    private static void VerifyFaultPages(int processor)
    {
        var first = faultPages + ((uint)processor * PagesPerProcessor * Page.Size);
        for (var index = 0u; index < PagesPerProcessor; index++)
        {
            var page = first + index * Page.Size;
            page.Store32(0, ((uint)processor + 1) * 0x10000 + index);
        }

        if (!VerifyMappingInterruptState(first))
        {
            Debug.WriteLine("##FAIL## mapping interrupt state");
            Debug.Fatal();
        }

        Interlocked.Increment(ref faultPagesWritten);
        while (Interlocked.CompareExchange(ref faultPagesWritten, 0, 0) != processorCount)
        {
        }

        for (var index = 0u; index < PagesPerProcessor; index++)
        {
            var page = first + index * Page.Size;
            if (page.Load32(0) != ((uint)processor + 1) * 0x10000 + index)
            {
                Debug.WriteLine("##FAIL## concurrent page faults");
                Debug.Fatal();
            }
        }
        Interlocked.Increment(ref faultPagesVerified);
    }

    [NoSafePoint]
    private static bool VerifyMappingInterruptState(Pointer page)
    {
        const uint interruptFlag = 0x200;
        var physical = Platform.PageTable.GetPhysicalAddressFromVirtual(page);
        var original = InterruptState.SaveAndDisable();
        InterruptState.Restore(original);
        Platform.PageTable.MapVirtualAddressToPhysical(page, physical);
        var afterEnabled = InterruptState.SaveAndDisable();
        Platform.PageTable.MapVirtualAddressToPhysical(page, physical);
        var afterDisabled = InterruptState.SaveAndDisable();
        InterruptState.Restore(afterDisabled);
        InterruptState.Restore(original);
        return (original & interruptFlag) != 0 && (afterEnabled & interruptFlag) != 0 &&
            (afterDisabled & interruptFlag) == 0;
    }

    [NoSafePoint]
    private static bool VerifyInterruptState()
    {
        const uint interruptFlag = 0x200;
        var outer = InterruptState.SaveAndDisable();
        var inner = InterruptState.SaveAndDisable();
        InterruptState.Restore(inner);
        var stillDisabled = InterruptState.SaveAndDisable();
        InterruptState.Restore(stillDisabled);
        InterruptState.Restore(outer);
        var restored = InterruptState.SaveAndDisable();
        InterruptState.Restore(restored);
        return (outer & interruptFlag) != 0 && (inner & interruptFlag) == 0 &&
            (stillDisabled & interruptFlag) == 0 && (restored & interruptFlag) != 0;
    }
}
