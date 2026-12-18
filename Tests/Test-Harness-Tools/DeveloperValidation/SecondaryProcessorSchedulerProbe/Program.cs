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

    public static void Main()
    {
        Mosa.BareMetal.TestWorld.x86.Boot.ForceInclude();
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
        Interlocked.Increment(ref completedWorkers);
    }

    private static void FirstThread()
    {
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

    private static void ReportProgress()
    {
        if (Interlocked.CompareExchange(ref firstObserved, 0, 0) != 0 &&
            Interlocked.CompareExchange(ref secondObserved, 0, 0) != 0 &&
            Interlocked.CompareExchange(ref completedWorkers, 0, 0) == 16 &&
            Interlocked.CompareExchange(ref passed, 1, 0) == 0)
        {
            Debug.WriteLine("Scheduler probe: sixteen workers completed");
            Debug.WriteLine("Scheduler probe: both threads observed preemption");
            Debug.WriteLine("##PASS##");
        }
    }
}
