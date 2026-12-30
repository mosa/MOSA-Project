// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;

namespace Mosa.Kernel.BareMetal;

public static class SchedulerPlacementProbe
{
    private static int[] progress;
    private static int[] selected;
    private static uint[] workerIds;
    private static int release;

    public static void Prepare()
    {
        if (Scheduler.ProcessorSlotCount != 4 || ProcessorInformation.TopologySlotCount != 4)
            Fail("expected four logical processors");

        var topology = new ProcessorTopologyInfo[4];
        for (var slot = 0; slot < topology.Length; slot++)
            topology[slot] = ProcessorInformation.GetTopology(slot);

        var map = SchedulerDispatch.BuildCoreMap(topology, 4);
        var coreCount = 0;
        for (var slot = 0; slot < map.Length; slot++)
            if (map[slot] == slot)
                coreCount++;

        if (coreCount != 2 && coreCount != 4)
            Fail("expected four distinct cores or two cores with two siblings");

        var snapshots = new ThreadSnapshot[64];
        var total = Scheduler.CaptureActiveThreads(snapshots);
        if (total > snapshots.Length)
            Fail("too many existing threads");

        var baseline = new int[4];
        for (var index = 0; index < total; index++)
        {
            var thread = snapshots[index];
            if (thread.Index >= 4 && thread.Status == ThreadStatus.Running)
                baseline[thread.ProcessorIndex]++;
        }

        var maximum = 0;
        for (var slot = 0; slot < baseline.Length; slot++)
            if (baseline[slot] > maximum)
                maximum = baseline[slot];

        progress = new int[Scheduler.ThreadSlotCount];
        for (var slot = 0; slot < baseline.Length; slot++)
            for (var count = baseline[slot]; count < maximum; count++)
                Scheduler.CreateThreadOnProcessor(Worker, slot, "placement baseline");

        selected = new int[coreCount == 4 ? 8 : 4];
        workerIds = new uint[selected.Length];
        var perSlot = new int[4];
        for (var index = 0; index < selected.Length; index++)
        {
            var id = Scheduler.CreateThread(Worker, "placement worker");
            if (!Scheduler.TryGetThread(id, out var thread))
                Fail("missing worker");

            workerIds[index] = id;
            selected[index] = thread.ProcessorIndex;
            perSlot[thread.ProcessorIndex]++;
        }

        if (coreCount == 4)
        {
            for (var slot = 0; slot < perSlot.Length; slot++)
                if (perSlot[slot] != 2)
                    Fail("eight workers were not distributed 2/2/2/2");
        }
        else
        {
            if (map[selected[0]] == map[selected[1]])
                Fail("first two workers share a core");

            for (var slot = 0; slot < perSlot.Length; slot++)
                if (perSlot[slot] != 1)
                    Fail("four workers did not use all siblings");
        }

        VerifySyntheticMap();
        Debug.WriteLine("scheduler.placement.assigned cores=" + coreCount + " threads=" + selected.Length);
        for (var slot = 0; slot < perSlot.Length; slot++)
            Debug.WriteLine("scheduler.placement.slot slot=" + slot + " core=" + map[slot] + " baseline=" + baseline[slot] + " workers=" + perSlot[slot]);

        Scheduler.CreateThreadOnProcessor(Coordinate, 0, "placement validation");
    }

    private static void VerifySyntheticMap()
    {
        var topology = new ProcessorTopologyInfo[32];
        for (var slot = 0; slot < topology.Length; slot++)
            topology[slot] = new ProcessorTopologyInfo(slot, (uint)slot, 0, (uint)(slot / 2), (uint)(slot / 2),
                (uint)(slot % 2), (uint)(slot % 2), ProcessorTopologyInfo.UnknownCoreType,
                ProcessorTopologyInfo.UnknownCacheSize, ProcessorTopologyInfo.UnknownCacheSize, ProcessorTopologyInfo.UnknownCacheSize);

        var map = SchedulerDispatch.BuildCoreMap(topology, 32);
        var counts = new int[32];
        var seenCores = new bool[32];
        for (var index = 0; index < 17; index++)
        {
            var slot = SchedulerDispatch.SelectLeastLoadedAndReserve(counts, map);
            if ((index < 16 && seenCores[map[slot]]) || (index == 16 && !seenCores[map[slot]]) || counts[slot] != 1)
                Fail("synthetic 16-core placement");

            seenCores[map[slot]] = true;
        }

        Debug.WriteLine("scheduler.placement.synthetic 16 cores 17 threads passed");
    }

    private static void Worker()
    {
        var thread = Scheduler.GetCurrentThread();
        while (Interlocked.CompareExchange(ref release, 0, 0) == 0)
        {
            for (var iteration = 0; iteration < 4096; iteration++)
                Interlocked.Increment(ref progress[thread.Index]);

            Platform.Scheduler.Yield();
        }
    }

    private static void Coordinate()
    {
        for (var index = 0; index < workerIds.Length; index++)
        {
            while (Interlocked.CompareExchange(ref progress[workerIds[index]], 0, 0) == 0)
                Platform.Scheduler.Yield();

            Debug.WriteLine("scheduler.placement.progress thread=" + workerIds[index] + " slot=" + selected[index] +
                " iterations=" + Interlocked.CompareExchange(ref progress[workerIds[index]], 0, 0));
        }

        Interlocked.Exchange(ref release, 1);
        Debug.WriteLine("scheduler.placement.workers passed");
        Debug.WriteLine("##PASS##");
    }

    private static void Fail(string reason)
    {
        Debug.WriteLine("##FAIL## scheduler placement: " + reason);
        Debug.Fatal();
    }
}
