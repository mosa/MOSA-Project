// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Kernel.BareMetal;
using Mosa.Kernel.BareMetal.ARM64;
using Mosa.Kernel.BareMetal.BootMemory;
using Mosa.Runtime;

namespace ARM64SchedulerProbe;

public static class Boot
{
    private static Pointer serial;
    private static int completedProcessors;

    public static void Main() => Halt();

    public static void ForceInclude() => PlatformPlug.ForceInclude();

    public static void LimineInitialize(ulong request)
    {
        var directMap = new Pointer(request).Load64(136);
        if (directMap == 0)
            Halt();

        var offset = new Pointer(directMap).Load64(8);
        if (offset == 0 || offset > ulong.MaxValue - 0x09000000UL)
            Halt();

        serial = new Pointer(offset + 0x09000000UL);
        Write("SCHEDULER BOOT\n");
        if (!LimineBootState.TryInitialize(request, 1024 * 1024, 64 * 1024 * 1024))
        {
            Write("BOOT MEMORY FAIL\n##FAIL##\n");
            Halt();
        }

        InitialGCMemory.Initialize();
        Debug.Enable();
        Mosa.Runtime.ARM64.Native.InstallVectors();
        Platform.Interrupt.Initialize();
        Write("RUNTIME INIT\n");
        StartUp.InitializeAssembly();
        Write("STATIC INIT OK\n");
        StartUp.InitializeRuntimeMetadata();
        Write("RUNTIME INIT OK\n");
        BootPageAllocator.Setup();
        BootMemoryMap.Setup();
        PageFrameAllocator.Setup();
        VirtualPageAllocator.Setup();
        BootSettings.EnableSecondaryProcessors = true;
        Platform.StartSecondaryProcessors();
        if (Platform.GetProcessorCount() != 4)
        {
            Write("SMP FAIL\n##FAIL##\n");
            Halt();
        }

        GCMemory.Setup();
        VirtualMemoryAllocator.Setup();
        Scheduler.Setup();
        Scheduler.CreateThreadOnProcessor(Worker0, 0);
        Scheduler.CreateThreadOnProcessor(Worker1, 1);
        Scheduler.CreateThreadOnProcessor(Worker2, 2);
        Scheduler.CreateThreadOnProcessor(Worker3, 3);

        Write("PROCESSOR CHECK\n");
        if (Platform.Scheduler.GetProcessorIndex() != 0)
        {
            Write("BSP INDEX FAIL\n##FAIL##\n");
            Halt();
        }

        Write("SCHEDULER START\n");
        Scheduler.Start();
        Write("SCHEDULER RETURNED\n##FAIL##\n");
        Halt();
    }

    private static void Worker0() => Worker(0);
    private static void Worker1() => Worker(1);
    private static void Worker2() => Worker(2);
    private static void Worker3() => Worker(3);

    private static void Worker(int expectedProcessor)
    {
        var processor = Platform.Scheduler.GetProcessorIndex();
        if (processor != expectedProcessor)
        {
            Write("PROCESSOR INVALID\n##FAIL##\n");
            Halt();
        }

        var initialTicks = Scheduler.GetProcessorClockTicks(processor);
        var attempts = 0;
        while (Scheduler.GetProcessorClockTicks(processor) - initialTicks < 2)
        {
            if (++attempts == 1000000)
            {
                Write("TIMER TIMEOUT\n##FAIL##\n");
                Halt();
            }

            Platform.Scheduler.Yield();
        }

        var bit = 1 << processor;
        int before;
        int after;
        do
        {
            before = Interlocked.CompareExchange(ref completedProcessors, 0, 0);
            if ((before & bit) != 0)
            {
                Write("DUPLICATE WORKER\n##FAIL##\n");
                Halt();
            }
            after = before | bit;
        }
        while (Interlocked.CompareExchange(ref completedProcessors, after, before) != before);

        if (after == 15)
        {
            Write("WORKERS 4\n##PASS##\n");
            Halt();
        }
    }

    private static void Write(string text)
    {
        for (var index = 0; index < text.Length; index++)
        {
            while ((serial.Load32(0x18) & 0x20) != 0)
            { }

            serial.Store32((byte)text[index]);
        }
    }

    private static void Halt()
    {
        while (true)
        { }
    }
}
