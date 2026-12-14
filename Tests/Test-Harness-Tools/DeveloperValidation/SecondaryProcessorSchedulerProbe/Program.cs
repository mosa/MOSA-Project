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
    private static int passed;

    public static void Main()
    {
        Mosa.BareMetal.TestWorld.x86.Boot.ForceInclude();
        Scheduler.CreateThread(FirstThread);
        Scheduler.CreateThread(SecondThread);
        Scheduler.Start();
        Debug.WriteLine("##FAIL## scheduler returned");
        while (true) { }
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
            Interlocked.CompareExchange(ref passed, 1, 0) == 0)
        {
            Debug.WriteLine("Scheduler probe: both threads observed preemption");
            Debug.WriteLine("##PASS##");
        }
    }
}
