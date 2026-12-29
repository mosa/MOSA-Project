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

        for (var slot = 0; slot < slots; slot++)
            Scheduler.CreateThreadOnProcessor(Worker, slot, "lock stress worker");

        Scheduler.CreateThreadOnProcessor(Coordinate, 0, "lock stress validation");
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

        Debug.WriteLine("scheduler.lock_stress passed slots=" + slots + " count=" + count + " overlaps=" + overlaps);
        Debug.WriteLine("##PASS##");
    }
}
