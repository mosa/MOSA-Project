// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Kernel.BareMetal;

namespace Mosa.Tests.MulticoreLockStress;

public static class Program
{
    private const int Iterations = 10000;
    private const int ExpectedCount = 2 * Iterations;
    private const int ExpectedSum = 3 * Iterations;

    private static readonly object Gate = new();
    private static int nextWorker;
    private static int ready;
    private static int finished;
    private static int firstProcessor;
    private static int secondProcessor;
    private static int count;
    private static int sum;
    private static int insideLock;
    private static int overlaps;

    public static void Main()
    {
        Mosa.BareMetal.TestWorld.x86.Boot.ForceInclude();
        Scheduler.CreateThread(Worker);
        Scheduler.CreateThread(Worker);
        Scheduler.Start();
        Debug.WriteLine("##FAIL## scheduler returned");
        Debug.Fatal();
    }

    private static void Worker()
    {
        var worker = Interlocked.Increment(ref nextWorker);
        var processor = Platform.Scheduler.GetProcessorIndex();
        if (worker == 1)
            firstProcessor = processor;
        else if (worker == 2)
            secondProcessor = processor;
        else
        {
            Debug.WriteLine("##FAIL## unexpected worker");
            Debug.Fatal();
        }

        Interlocked.Increment(ref ready);
        while (Interlocked.CompareExchange(ref ready, 0, 0) != 2)
        {
        }

        for (var iteration = 0; iteration < Iterations; iteration++)
        {
            lock (Gate)
            {
                if (Interlocked.Increment(ref insideLock) != 1)
                    Interlocked.Increment(ref overlaps);
                count++;
                sum += worker;
                Interlocked.Decrement(ref insideLock);
            }
        }

        if (Interlocked.Increment(ref finished) != 2)
            return;

        Debug.WriteLine("Multicore lock stress: count: ", (ulong)count);
        Debug.WriteLine("Multicore lock stress: sum: ", (ulong)sum);
        Debug.WriteLine("Multicore lock stress: overlaps: ", (ulong)overlaps);
        if (firstProcessor < 0 || secondProcessor < 0 || firstProcessor == secondProcessor ||
            count != ExpectedCount || sum != ExpectedSum || overlaps != 0)
        {
            Debug.WriteLine("##FAIL## multicore lock stress");
            Debug.Fatal();
        }

        Debug.WriteLine("Multicore lock stress: distinct processors verified");
        Debug.WriteLine("##PASS##");
    }
}
