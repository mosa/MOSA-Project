// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Kernel.BareMetal;

namespace Mosa.Tests.SecondaryProcessorSchedulerProbe;

public static class Program
{
    private static int firstProgress;
    private static int secondProgress;
    private static int firstObserved;
    private static int secondObserved;
    private static int completedWorkers;
    private static int passed;
    private static int parallelChecked;
    private static int parallelOtherProcessor;
    private static int parallelCallerObserved;
    private static int parallelCaller;
    private static int bspObserved;
    private static int failureMode;
    private static int failureStarted;
    private static int nestedCount;
    private static int[] iterations;
    private static int[] perProcessorWorkers;

    public static void Main()
    {
        Mosa.BareMetal.TestWorld.x86.Boot.ForceInclude();
        perProcessorWorkers = new int[256];
        var first = Scheduler.CreateThread(FirstThread);
        var second = Scheduler.CreateThread(SecondThread);
        VerifyThread(first, 0);
        VerifyThread(second, first);
        var previous = second;
        for (var worker = 0; worker < 16; worker++)
        {
            var index = Scheduler.CreateThread(FiniteWorker);
            VerifyThread(index, previous);
            previous = index;
        }
        Scheduler.Start();
        Debug.WriteLine("##FAIL## scheduler returned");
        while (true) { }
    }

    private static void VerifyThread(uint index, uint previous)
    {
        if (!Scheduler.TryGetThread(index, out var thread) ||
            thread.StackTop.ToUInt32() - thread.StackBottom.ToUInt32() != Page.Size * 8 ||
            (previous != 0 && (!Scheduler.TryGetThread(previous, out var prior) || thread.ID <= prior.ID)))
        {
            Debug.WriteLine("##FAIL## scheduler stack or thread identity");
            Debug.Fatal();
        }
    }

    private static void FiniteWorker()
    {
        var processor = Platform.Scheduler.GetProcessorIndex();
        if (processor >= 0 && processor < perProcessorWorkers.Length)
            Interlocked.Increment(ref perProcessorWorkers[processor]);

        var allocated = GCMemory.AllocateMemory(64);
        if (!allocated.IsNull)
            Interlocked.Increment(ref completedWorkers);
    }

    private static void FirstThread()
    {
        if (Scheduler.ProcessorSlotCount > 1)
            CheckParallelFor();
        Interlocked.Exchange(ref parallelChecked, 1);
        var previous = Interlocked.CompareExchange(ref secondProgress, 0, 0);
        while (true)
        {
            Interlocked.Increment(ref firstProgress);
            if (Interlocked.CompareExchange(ref secondProgress, 0, 0) != previous)
                Interlocked.Exchange(ref firstObserved, 1);
            ReportProgress();
        }
    }

    private static void SecondThread()
    {
        var previous = Interlocked.CompareExchange(ref firstProgress, 0, 0);
        while (true)
        {
            Interlocked.Increment(ref secondProgress);
            if (Interlocked.CompareExchange(ref firstProgress, 0, 0) != previous)
                Interlocked.Exchange(ref secondObserved, 1);
            ReportProgress();
        }
    }

    private static void CheckParallelFor()
    {
        iterations = new int[128];
        parallelCaller = Platform.Scheduler.GetProcessorIndex();
        Scheduler.ParallelFor(0, iterations.Length, ParallelIteration);
        for (var index = 0; index < iterations.Length; index++)
            if (iterations[index] != 1)
                Debug.Fatal();
        if (Interlocked.CompareExchange(ref parallelOtherProcessor, 0, 0) == 0)
            Debug.Fatal();
        var slots = CountUsedSlots();
        for (var call = 0; call < 100; call++)
            Scheduler.ParallelFor(0, 8, EmptyIteration);
        if (CountUsedSlots() != slots)
            Debug.Fatal();
        Scheduler.ParallelFor(0, 16, NestedIteration);
        if (nestedCount != 48)
            Debug.Fatal();
        CheckFailure(1);
        CheckFailure(2);
        Interlocked.Exchange(ref parallelOtherProcessor, 0);
        Interlocked.Exchange(ref parallelCallerObserved, 0);
        iterations = new int[128];
        Scheduler.ParallelFor(0, iterations.Length, ParallelIteration);
        if (parallelOtherProcessor == 0 || parallelCallerObserved == 0)
            Debug.Fatal();
        if (parallelCaller != 0)
        {
            Scheduler.ParallelFor(0, 2, BspIteration);
            if (bspObserved == 0)
                Debug.Fatal();
        }
        Debug.WriteLine("Scheduler probe: persistent parallel pool passed");
    }

    private static void BspIteration(int index)
    {
        if (Platform.Scheduler.GetProcessorIndex() == 0)
            Interlocked.Exchange(ref bspObserved, 1);
        else if (index == 0)
            while (Interlocked.CompareExchange(ref bspObserved, 0, 0) == 0)
                Platform.Scheduler.Yield();
    }

    private static void CheckFailure(int mode)
    {
        failureMode = mode;
        failureStarted = 0;
        var caught = false;
        try
        {
            Scheduler.ParallelFor(0, 128, FailingIteration);
        }
        catch (System.InvalidOperationException)
        {
            caught = true;
        }
        if (!caught)
            Debug.Fatal();
    }

    private static void FailingIteration(int index)
    {
        var caller = Platform.Scheduler.GetProcessorIndex() == parallelCaller;
        if ((failureMode == 1 && caller) || (failureMode == 2 && !caller))
        {
            Interlocked.Exchange(ref failureStarted, 1);
            throw new System.InvalidOperationException();
        }
        while (Interlocked.CompareExchange(ref failureStarted, 0, 0) == 0)
            Platform.Scheduler.Yield();
    }

    private static void NestedIteration(int index) => Scheduler.ParallelFor(0, 3, CountNested);

    private static void CountNested(int index) => Interlocked.Increment(ref nestedCount);

    private static int CountUsedSlots()
    {
        var count = 0;
        for (var slot = 0u; slot < Scheduler.ThreadSlotCount; slot++)
            if (Scheduler.TryGetThread(slot, out var thread) && thread.Status != ThreadStatus.Empty)
                count++;
        return count;
    }

    private static void ParallelIteration(int index)
    {
        if (Platform.Scheduler.GetProcessorIndex() != parallelCaller)
            Interlocked.Exchange(ref parallelOtherProcessor, 1);
        else
            Interlocked.Exchange(ref parallelCallerObserved, 1);
        if (index == 0)
            while (Interlocked.CompareExchange(ref parallelOtherProcessor, 0, 0) == 0 ||
                   Interlocked.CompareExchange(ref parallelCallerObserved, 0, 0) == 0)
                Platform.Scheduler.Yield();
        Interlocked.Increment(ref iterations[index]);
    }

    private static void EmptyIteration(int index) { }

    private static void ReportProgress()
    {
        if (Interlocked.CompareExchange(ref firstObserved, 0, 0) != 0 &&
            Interlocked.CompareExchange(ref secondObserved, 0, 0) != 0 &&
            Interlocked.CompareExchange(ref parallelChecked, 0, 0) != 0 &&
            Interlocked.CompareExchange(ref completedWorkers, 0, 0) == 16 &&
            Interlocked.CompareExchange(ref passed, 1, 0) == 0)
        {
            Debug.WriteLine("Scheduler probe: sixteen workers completed allocations");
            Debug.WriteLine("Scheduler probe: both threads observed preemption");

            var processorsWithWorkers = 0;
            for (var processor = 0; processor < perProcessorWorkers.Length; processor++)
            {
                if (Interlocked.CompareExchange(ref perProcessorWorkers[processor], 0, 0) != 0)
                    processorsWithWorkers++;
            }

            var processorCount = Platform.GetProcessorCount();
            var processorSlots = Platform.Scheduler.GetProcessorSlotCount();
            var started = Scheduler.StartedProcessorCount;
            var environmentCount = System.Environment.ProcessorCount;
            Debug.WriteLine("Scheduler probe: processors with workers: ", (ulong)processorsWithWorkers);
            Debug.WriteLine("Scheduler probe: online processor count: ", (ulong)processorCount);
            Debug.WriteLine("Scheduler probe: processor slots: ", (ulong)processorSlots);
            Debug.WriteLine("Scheduler probe: environment processor count: ", (ulong)environmentCount);
            if (environmentCount != started || started != processorSlots)
            {
                Debug.WriteLine("Scheduler probe: not all scheduler processors started");
                Debug.Fatal();
            }
            if (processorSlots > 1 && (processorsWithWorkers != processorCount || processorSlots != processorCount))
            {
                Debug.WriteLine("Scheduler probe: ordinary threads were not distributed across all online processors");
                Debug.Fatal();
            }
            Debug.WriteLine("##PASS##");
        }
    }
}
