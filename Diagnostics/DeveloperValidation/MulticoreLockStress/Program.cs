// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.DeviceDriver.ISA;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Services;
using Mosa.Kernel.BareMetal;
using Mosa.Kernel.BareMetal.IPC;
using Mosa.Runtime;
using Mosa.Runtime.x86;

namespace Mosa.Tests.MulticoreLockStress;

public static class Program
{
    private const int Iterations = 10000;
    private const int SwitchRounds = 50;
    private const int MaximumProcessors = 8;
    private const uint PagesPerProcessor = 16;
    private const int ObjectsPerProcessor = 64;
    private const int ManualBlocksPerProcessor = 16;
    private const int ThreadsPerProcessor = 8;
    private const byte SyntheticVector = 0x37;

    private static uint[] createdThreadSlots;
    private static int creatorsReady;
    private static int creatorsFinished;
    private static int createdThreadsRan;
    private static int threadCreationVerified;
    private static int recyclableThreadsRan;
    private static int recycleTurn;
    private static int recyclingVerified;
    private static int recyclablePublished;
    private static int recyclableChecked;
    private static int recyclableReaped;
    private static Mosa.Kernel.BareMetal.Thread[] recyclableThreads;
    private static SystemCallRequest[] recyclableRequests;
    private static uint[] syscallSlots;
    private static object[] syscallResponses;
    private static SystemCallRequest[] syscallRequests;
    private static int[] syscallPhase;
    private static int syscallsCreated;
    private static int syscallsCompleted;
    private static ServiceEndpoint[] serviceEndpoints;
    private static int serviceClientsCompleted;
    private static int servicesVerified;
    private static uint[] closingClientSlots;
    private static int closingClientsCreated;
    private static int closedClientsCompleted;
    private static int serviceClosuresVerified;
    private static int interruptQueueReady;
    private static int interruptQueuePublished;
    private static int interruptQueueVerified;
    private static readonly KeyboardScanCodeQueue KeyboardQueue = new();
    private static int keyboardQueueVerified;
    private static DeviceService deviceService;
    private static Device interruptTestDevice;
    private static Device interruptDynamicDevice;
    private static Device interruptTimerDevice;
    private static byte rtcRegisterA;
    private static byte rtcRegisterB;
    private static int deviceTimerCalls;
    private static int deviceDispatchCalls;
    private static int deviceDispatchBadState;
    private static int deviceDispatchStarted;
    private static int deviceDispatchFinished;
    private static int deviceDispatchVerified;
    private static Pointer[] manualBlocks;
    private static int manualBlocksAllocated;
    private static int manualBlocksVerified;
    private static byte[][] managedObjects;
    private static int objectsAllocated;
    private static int objectsVerified;
    private static readonly object Gate = new();
    private static Pointer faultPages;
    private static Pointer sharedFaultPages;
    private static int[] sharedFaultReady;
    private static int[] sharedFaultWritten;
    private static Pointer shootdownPage;
    private static Pointer[] shootdownFrames;
    private static Pointer[] shootdownAliases;
    private static Pointer[] shootdownPrivatePages;
    private static int shootdownPrepared;
    private static int shootdownPrimed;
    private static int shootdownPublished;
    private static int shootdownChecked;
    private static int unmapPrepared;
    private static int unmapPrimed;
    private static int unmapPublished;
    private static int unmapChecked;
    private static int unmapRestored;
    private static uint[] unmapRequests;
    private static uint[] unmapAcknowledgements;
    private static int protectReady;
    private static int protectReleased;
    private static int protectMismatch;
    private static int shootdownConcurrentReady;
    private static int shootdownConcurrentDone;
    private static int shootdownMonitorHeld;
    private static int shootdownMonitorAttempting;
    private static int shootdownMonitorDone;
    private static int sharedFaultBaselineReady;
    private static uint sharedFaultBaselineFrames;
    private static int sharedFaultsVerified;
    private static int faultPagesWritten;
    private static int faultPagesVerified;
    private static Pointer[] physicalPages;
    private static int framesAllocated;
    private static int framesChecked;
    private static int framesVerified;
    private static Pointer[] reservedPages;
    private static int reservationsAllocated;
    private static int reservationsVerified;
    private static int[] peerReady;
    private static int[] peerRan;
    private static uint[] peerSlots;
    private static uint[] workerSlots;
    private static object[] abandonedMonitorGates;
    private static Pointer[] extendedStates;
    private static int extendedStatesVerified;
    private static int xsaveProcessors;
    private static object[] monitorGates;
    private static int[] monitorReady;
    private static int[] monitorAttempted;
    private static int[] monitorReleased;
    private static int[] monitorCompleted;
    private static int monitorsVerified;
    private static int[] preemptionReady;
    private static int[] preemptionPeer;
    private static int[] preemptionAcknowledged;
    private static int preemptionVerified;
    private static int schedulingVerified;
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
    private static SystemCallRequest[] idleWakeRequests;
    private static uint[] idleWakeThreads;
    private static int[] idleWakeReady;
    private static int[] idleWakeCompleted;
    private static int[] idleWakeRelease;
    private static int[] idleWakePeerRan;

    public static void Main()
    {
        Mosa.BareMetal.TestWorld.x86.Boot.ForceInclude();
        BootOptions.SetupStaticOptions();
        if (BootOptions.IsValue("x86-idle-wakeup-test", "1"))
        {
            StartIdleWakeupProbe();
            Debug.Fatal();
        }
        SchedulerLockStressProbe.VerifyFrameReservationAccounting();
        SchedulerLockStressProbe.VerifyManagedHeapGrowth();
        VerifyHeapGrowth();
        deviceService = Mosa.Kernel.BareMetal.Kernel.ServiceManager.GetFirstService<DeviceService>();
        if (deviceService == null)
            Debug.Fatal();
        var syntheticGsi = -1;
        for (var gsi = 16u; gsi < 24; gsi++)
        {
            if (Platform.Interrupt.GetIRQVector(gsi) == SyntheticVector)
                syntheticGsi = (int)gsi;
        }
        if (syntheticGsi < 0 || Platform.Interrupt.GetDeviceIRQ(SyntheticVector) != Platform.Interrupt.ResolveDeviceIRQ((uint)syntheticGsi, false))
        {
            Debug.WriteLine("##FAIL## synthetic IOAPIC vector is not routed");
            Debug.Fatal();
        }
        interruptTestDevice = new Device { DeviceDriver = new StressInterruptDriver(), Resources = new HardwareResources(new(), new(), (byte)syntheticGsi), Status = DeviceStatus.Online };
        interruptDynamicDevice = new Device { DeviceDriver = new StressInterruptDriver(), Resources = new HardwareResources(new(), new(), (byte)syntheticGsi), Status = DeviceStatus.Online };
        interruptTimerDevice = new Device { BusType = DeviceBusType.ISA, DeviceDriver = new StressTimerDriver(), Resources = new HardwareResources(new(), new(), 8), Status = DeviceStatus.Online };
        deviceService.AddInterruptHandler(interruptTestDevice);
        deviceService.AddInterruptHandler(interruptTimerDevice);
        StartRtcInterrupts();
        processorCount = Platform.Scheduler.GetProcessorSlotCount();
        if (processorCount < 2 || processorCount > MaximumProcessors)
        {
            Debug.WriteLine("##FAIL## unsupported processor count");
            Debug.Fatal();
        }
        faultPages = VirtualPageAllocator.ReservePages((uint)processorCount * PagesPerProcessor);
        sharedFaultPages = VirtualPageAllocator.ReservePages(PagesPerProcessor);
        sharedFaultReady = new int[(int)PagesPerProcessor];
        sharedFaultWritten = new int[(int)PagesPerProcessor];
        unmapRequests = new uint[processorCount];
        unmapAcknowledgements = new uint[processorCount];
        shootdownPage = VirtualPageAllocator.ReservePage();
        shootdownFrames = new Pointer[2];
        shootdownAliases = new Pointer[2];
        for (var index = 0; index < 2; index++)
        {
            shootdownFrames[index] = PageFrameAllocator.Allocate();
            if (shootdownFrames[index].IsNull)
                Debug.Fatal();
            shootdownAliases[index] = VirtualPageAllocator.ReservePage();
            PageTable.MapVirtualAddressToPhysical(shootdownAliases[index], shootdownFrames[index]);
        }
        shootdownAliases[0].Store32(0, 0x12345678);
        PageTable.MapVirtualAddressToPhysical(shootdownPage, shootdownFrames[0]);
        shootdownPrivatePages = new Pointer[processorCount];
        for (var index = 0; index < processorCount; index++)
        {
            shootdownPrivatePages[index] = VirtualPageAllocator.ReservePage();
            PageTable.MapVirtualAddressToPhysical(shootdownPrivatePages[index], shootdownFrames[0]);
        }
        VerifyPhysicalAliasSnapshot();
        physicalPages = new Pointer[processorCount * 2];
        reservedPages = new Pointer[processorCount * 2];
        managedObjects = new byte[processorCount * ObjectsPerProcessor][];
        manualBlocks = new Pointer[processorCount * ManualBlocksPerProcessor];
        createdThreadSlots = new uint[processorCount * ThreadsPerProcessor];
        recyclableThreads = new Mosa.Kernel.BareMetal.Thread[processorCount];
        recyclableRequests = new SystemCallRequest[processorCount];
        syscallSlots = new uint[processorCount];
        syscallResponses = new object[processorCount];
        syscallRequests = new SystemCallRequest[processorCount];
        syscallPhase = new int[processorCount];
        serviceEndpoints = new ServiceEndpoint[processorCount];
        closingClientSlots = new uint[processorCount * 2];
        for (var processor = 0; processor < processorCount; processor++)
        {
            syscallResponses[processor] = new object();
            if (!SystemCall.TryRegisterService(ServiceId(processor), out serviceEndpoints[processor]) ||
                SystemCall.TryRegisterService(ServiceId(processor), out _))
            {
                Debug.WriteLine("##FAIL## service registration");
                Debug.Fatal();
            }
        }
        peerReady = new int[processorCount];
        peerRan = new int[processorCount];
        peerSlots = new uint[processorCount];
        workerSlots = new uint[processorCount];
        abandonedMonitorGates = new object[processorCount];
        monitorGates = new object[processorCount];
        monitorReady = new int[processorCount];
        monitorAttempted = new int[processorCount];
        monitorReleased = new int[processorCount];
        monitorCompleted = new int[processorCount];
        preemptionReady = new int[processorCount];
        preemptionPeer = new int[processorCount];
        preemptionAcknowledged = new int[processorCount];
        for (var processor = 0; processor < processorCount; processor++)
        {
            monitorGates[processor] = new object();
            abandonedMonitorGates[processor] = new object();
        }
        extendedStates = new Pointer[processorCount * 2];
        for (var index = 0; index < extendedStates.Length; index++)
        {
            var state = VirtualMemoryAllocator.AllocateMemory(1536, 16).Address;
            state.Store16(0, (ushort)(0x037F | ((index % 4) << 10)));
            state.Store8(4, 0xFF);
            state.Store32(24, (uint)(0x1F80 | ((index % 4) << 13)));
            for (var register = 0u; register < 8; register++)
            {
                state.Store32(32 + register * 16, (uint)(index * 16) + register);
                state.Store32(36 + register * 16, 0x80000000);
                state.Store16(40 + register * 16, 0x3FFF);
            }
            for (var offset = 160u; offset < 288; offset++)
                state.Store8(offset, (byte)(offset + (uint)index * 7));
            extendedStates[index] = state;
        }
        for (var processor = 0; processor < processorCount; processor++)
            workerSlots[processor] = Scheduler.CreateThreadOnProcessor(Worker, processor);
        for (var processor = 0; processor < processorCount; processor++)
            peerSlots[processor] = Scheduler.CreateThreadOnProcessor(Peer, processor);
        Scheduler.Start();
        Debug.WriteLine("##FAIL## scheduler returned");
        Debug.Fatal();
    }

    private static void StartIdleWakeupProbe()
    {
        processorCount = Platform.Scheduler.GetProcessorSlotCount();
        if (processorCount < 2 || processorCount > MaximumProcessors)
            Debug.Fatal();
        idleWakeRequests = new SystemCallRequest[processorCount];
        idleWakeThreads = new uint[processorCount];
        idleWakeReady = new int[processorCount];
        idleWakeCompleted = new int[processorCount];
        idleWakeRelease = new int[processorCount];
        idleWakePeerRan = new int[processorCount];
        Scheduler.CreateThreadOnProcessor(IdleWakeController, 0);
        for (var slot = 1; slot < processorCount; slot++)
            idleWakeThreads[slot] = Scheduler.CreateThreadOnProcessor(IdleWakeSleeper, slot);
        Scheduler.Start();
    }

    private static void IdleWakeController()
    {
        var virtualPage = VirtualPageAllocator.ReservePage();
        var physicalPage = PageFrameAllocator.Allocate();
        if (physicalPage.IsNull)
            Debug.Fatal();
        for (var slot = 1; slot < processorCount; slot++)
        {
            var start = Scheduler.ClockTicks;
            while (Interlocked.CompareExchange(ref idleWakeReady[slot], 0, 0) == 0 || !Scheduler.IsProcessorIdle(slot))
            {
                if (Scheduler.ClockTicks - start > 200)
                    Debug.Fatal();
            }
        }
        PageTable.MapVirtualAddressToPhysical(virtualPage, physicalPage);
        Debug.WriteLine("x86 halted-core TLB shootdown verified");

        for (var slot = 1; slot < processorCount; slot++)
        {
            if (!Scheduler.TryGetThread(idleWakeThreads[slot], out var thread))
                Debug.Fatal();
            for (var round = 1; round <= 32; round++)
            {
                var start = Scheduler.ClockTicks;
                while (Interlocked.CompareExchange(ref idleWakeReady[slot], 0, 0) < round ||
                    thread.Status != ThreadStatus.Sleeping || !Scheduler.IsProcessorIdle(slot))
                {
                    if (Scheduler.ClockTicks - start > 200)
                        Debug.Fatal();
                }
                var sent = Scheduler.GetWakeupsSent(slot);
                var received = Scheduler.GetWakeupsReceived(slot);
                if (!Scheduler.TryCompleteSystemCall(idleWakeRequests[slot], null) ||
                    Scheduler.TryCompleteSystemCall(idleWakeRequests[slot], null))
                    Debug.Fatal();
                start = Scheduler.ClockTicks;
                while (Interlocked.CompareExchange(ref idleWakeCompleted[slot], 0, 0) < round)
                {
                    if (Scheduler.ClockTicks - start > 200)
                        Debug.Fatal();
                }
                if (Scheduler.GetWakeupsSent(slot) != sent + 1 || Scheduler.GetWakeupsReceived(slot) != received + 1 ||
                    Scheduler.GetWakeupsWhileBusy(slot) != 0)
                {
                    Debug.WriteLine("##FAIL## x86 idle wakeup slot: ", (ulong)slot);
                    Debug.Fatal();
                }
                if (round == 1)
                {
                    Scheduler.CreateThreadOnProcessor(IdleWakeBusyPeer, slot);
                    if (Scheduler.GetWakeupsSent(slot) != sent + 1)
                        Debug.Fatal();
                }
                Interlocked.Exchange(ref idleWakeRelease[slot], round);
            }
            var waitStart = Scheduler.ClockTicks;
            while (Interlocked.CompareExchange(ref idleWakePeerRan[slot], 0, 0) == 0)
            {
                if (Scheduler.ClockTicks - waitStart > 200)
                    Debug.Fatal();
            }
            Debug.WriteLine("x86 idle wakeup verified slot: ", (ulong)slot);
        }
        Debug.WriteLine("##PASS##");
    }

    private static void IdleWakeSleeper()
    {
        var slot = Platform.Scheduler.GetProcessorIndex();
        for (var round = 1; round <= 32; round++)
        {
            var request = Scheduler.BeginSystemCall();
            idleWakeRequests[slot] = request;
            Interlocked.Exchange(ref idleWakeReady[slot], round);
            Scheduler.WaitSystemCall(request);
            Interlocked.Exchange(ref idleWakeCompleted[slot], round);
            while (Interlocked.CompareExchange(ref idleWakeRelease[slot], 0, 0) < round)
                Native.Pause();
        }
    }

    private static void IdleWakeBusyPeer()
    {
        Interlocked.Exchange(ref idleWakePeerRan[Platform.Scheduler.GetProcessorIndex()], 1);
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
        const uint largeSize = 0x1100000;
        var large = VirtualMemoryAllocator.AllocateMemory(largeSize, Page.Size);
        if (large.Address.ToUInt32() % Page.Size != 0 || large.Address.Load32(-4) != largeSize ||
            large.Address.ToUInt32() <= thirdAddress || large.Address.ToUInt32() - thirdAddress < size + 4)
        {
            Debug.WriteLine("##FAIL## oversized manual heap");
            Debug.Fatal();
        }
        large.Address.Store32(0, 0x77777777);
        large.Address.Store32(largeSize - 4, 0x88888888);
        if (large.Address.Load32(0) != 0x77777777 || large.Address.Load32(largeSize - 4) != 0x88888888 ||
            third.Address.Load32(size - 4) != 0x66666666)
        {
            Debug.WriteLine("##FAIL## oversized manual heap contents");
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
        if (Scheduler.StartedProcessorCount != processorCount)
        {
            Debug.WriteLine("##FAIL## scheduler dispatched before all processors joined");
            Debug.Fatal();
        }

        if ((Native.GetCR4() & (1u << 18)) != 0)
            Interlocked.Increment(ref xsaveProcessors);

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
        VerifyShootdowns(processor);
        VerifyPollPageProtection(processor);
        VerifyPhysicalFrames(processor);
        VerifyVirtualReservations(processor);
        VerifyManagedObjects(processor);
        VerifyManualBlocks(processor);
        VerifyFaultPages(processor);
        VerifySharedFaultPages(processor);
        var ticksBefore = Scheduler.GetProcessorClockTicks(processor);
        var preemptionState = extendedStates[processor];
        ExtendedState.Save((preemptionState + 1024).ToUInt32());
        for (var round = 1; round <= 8; round++)
        {
            ExtendedState.Restore(preemptionState.ToUInt32());
            Interlocked.Exchange(ref preemptionReady[processor], round);
            while (Interlocked.CompareExchange(ref preemptionPeer[processor], 0, 0) < round)
                Native.Pause();
            ExtendedState.Save((preemptionState + 512).ToUInt32());
            VerifyCapturedExtendedState(processor);
            Interlocked.Exchange(ref preemptionAcknowledged[processor], round);
        }
        ExtendedState.Restore((preemptionState + 1024).ToUInt32());
        if (Scheduler.GetProcessorClockTicks(processor) - ticksBefore < 8)
        {
            Debug.WriteLine("##FAIL## missing processor timer ticks");
            Debug.Fatal();
        }
        Interlocked.Increment(ref preemptionVerified);
        VerifyMonitorOwner(processor);
        var savedValue = processor * 1000 + 17;
        for (var round = 1; round <= SwitchRounds; round++)
        {
            Interlocked.Exchange(ref peerReady[processor], round);
            VerifyExtendedState(processor);
            while (Interlocked.CompareExchange(ref peerRan[processor], 0, 0) != round)
                Platform.Scheduler.Yield();
            if (savedValue != processor * 1000 + 17)
            {
                Debug.WriteLine("##FAIL## scheduler corrupted worker state");
                Debug.Fatal();
            }
        }
        while (true)
        {
            Platform.Scheduler.Yield();
            if (!Scheduler.TryGetThread(peerSlots[processor], out var peer))
            {
                Debug.WriteLine("##FAIL## missing scheduler peer");
                Debug.Fatal();
            }
            if (peer.Status == ThreadStatus.Terminated)
                break;
        }
        Interlocked.Increment(ref schedulingVerified);
        VerifyConcurrentThreadCreation(processor);
        VerifyRecyclableThreads(processor);
        VerifyCrossCoreSystemCall(processor);
        VerifyServiceCalls(processor);
        VerifyServiceClosure(processor);
        VerifyInterruptQueue(processor);
        VerifyKeyboardQueue(processor);
        VerifyDeviceDispatch(processor);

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
        Debug.WriteLine("Multicore lock stress: XSAVE processors: ", (ulong)xsaveProcessors);
        Debug.WriteLine("Multicore lock stress: count: ", (ulong)count);
        Debug.WriteLine("Multicore lock stress: sum: ", (ulong)sum);
        Debug.WriteLine("Multicore lock stress: overlaps: ", (ulong)overlaps);
        for (var slot = 0; slot < processorCount; slot++)
        {
            Debug.WriteLine("Multicore lock stress: wakeups sent: ", (ulong)Scheduler.GetWakeupsSent(slot));
            Debug.WriteLine("Multicore lock stress: wakeups received: ", (ulong)Scheduler.GetWakeupsReceived(slot));
            if (Scheduler.GetWakeupsWhileBusy(slot) != 0)
            {
                Debug.WriteLine("##FAIL## reschedule delivered to busy processor: ", (ulong)slot);
                Debug.Fatal();
            }
        }
        if (Interlocked.CompareExchange(ref handoffComplete, 0, 0) != 1 ||
            Interlocked.CompareExchange(ref interruptStateVerified, 0, 0) != processorCount ||
            Interlocked.CompareExchange(ref faultPagesVerified, 0, 0) != processorCount ||
            Interlocked.CompareExchange(ref sharedFaultsVerified, 0, 0) != processorCount ||
            Interlocked.CompareExchange(ref framesVerified, 0, 0) != processorCount ||
            Interlocked.CompareExchange(ref reservationsVerified, 0, 0) != processorCount ||
            Interlocked.CompareExchange(ref objectsVerified, 0, 0) != processorCount ||
            Interlocked.CompareExchange(ref manualBlocksVerified, 0, 0) != processorCount ||
            Interlocked.CompareExchange(ref extendedStatesVerified, 0, 0) != processorCount ||
            Interlocked.CompareExchange(ref monitorsVerified, 0, 0) != processorCount ||
            Interlocked.CompareExchange(ref preemptionVerified, 0, 0) != processorCount ||
            Interlocked.CompareExchange(ref schedulingVerified, 0, 0) != processorCount ||
            Interlocked.CompareExchange(ref threadCreationVerified, 0, 0) != processorCount ||
            Interlocked.CompareExchange(ref recyclingVerified, 0, 0) != processorCount ||
            Interlocked.CompareExchange(ref recyclableThreadsRan, 0, 0) != processorCount * 8 ||
            Interlocked.CompareExchange(ref syscallsCompleted, 0, 0) != processorCount ||
            Interlocked.CompareExchange(ref servicesVerified, 0, 0) != processorCount ||
            Interlocked.CompareExchange(ref serviceClientsCompleted, 0, 0) != processorCount ||
            Interlocked.CompareExchange(ref serviceClosuresVerified, 0, 0) != processorCount ||
            Interlocked.CompareExchange(ref closedClientsCompleted, 0, 0) != processorCount * 2 ||
            Interlocked.CompareExchange(ref interruptQueueVerified, 0, 0) != 1 ||
            Interlocked.CompareExchange(ref keyboardQueueVerified, 0, 0) != 1 ||
            Interlocked.CompareExchange(ref deviceDispatchVerified, 0, 0) != 1 || processorMask != expectedMask ||
            count != expectedCount || sum != expectedSum || overlaps != 0)
        {
            Debug.WriteLine("##FAIL## multicore lock stress");
            Debug.Fatal();
        }

        Debug.WriteLine("Multicore lock stress: acknowledged TLB shootdowns verified");
        Debug.WriteLine("Multicore lock stress: concurrent page faults verified");
        Debug.WriteLine("Multicore lock stress: shared page faults verified");
        Debug.WriteLine("Multicore lock stress: physical frame allocation verified");
        Debug.WriteLine("Multicore lock stress: virtual reservations verified");
        Debug.WriteLine("Multicore lock stress: managed objects verified");
        Debug.WriteLine("Multicore lock stress: manual blocks verified");
        Debug.WriteLine("Multicore lock stress: interrupt state verified");
        Debug.WriteLine("Multicore lock stress: per-processor yield and termination verified");
        Debug.WriteLine("Multicore lock stress: concurrent thread creation verified");
        Debug.WriteLine("Multicore lock stress: recyclable thread identities verified");
        Debug.WriteLine("Multicore lock stress: cross-core syscall return verified");
        Debug.WriteLine("Multicore lock stress: registered IPC services verified");
        Debug.WriteLine("Multicore lock stress: IPC service closure verified");
        Debug.WriteLine("Multicore lock stress: concurrent interrupt queue verified");
        Debug.WriteLine("Multicore lock stress: keyboard queue verified");
        Debug.WriteLine("Multicore lock stress: device dispatch verified");
        Debug.WriteLine("Multicore lock stress: extended register state verified");
        Debug.WriteLine("Multicore lock stress: same-core recursive monitors verified");
        Debug.WriteLine("Multicore lock stress: monitor ownership accounting verified");
        Debug.WriteLine("Multicore lock stress: per-processor timer preemption verified");
        Debug.WriteLine("Multicore lock stress: coordinated handoff completed");
        Debug.WriteLine("Multicore lock stress: all processor slots verified");
        Debug.WriteLine("##PASS##");
    }

    private sealed class StressInterruptDriver : BaseDeviceDriver
    {
        public override void Initialize() { }
        [NoSafePoint]
        public override bool OnInterrupt()
        {
            var state = Platform.Interrupt.SaveAndDisable();
            if ((state & 0x200) != 0)
                Interlocked.Increment(ref deviceDispatchBadState);
            Platform.Interrupt.Restore(state);
            Interlocked.Increment(ref deviceDispatchCalls);
            return true;
        }
    }

    private sealed class StressTimerDriver : BaseDeviceDriver
    {
        public override void Initialize() { }
        [NoSafePoint]
        public override bool OnInterrupt()
        {
            var state = Platform.Interrupt.SaveAndDisable();
            if ((state & 0x200) != 0)
                Interlocked.Increment(ref deviceDispatchBadState);
            Native.Out8(0x70, 0x0C);
            var status = Native.In8(0x71);
            Platform.Interrupt.Restore(state);
            if ((status & 0x40) == 0)
                return false;
            Interlocked.Increment(ref deviceTimerCalls);
            return true;
        }
    }

    private static void StartRtcInterrupts()
    {
        var state = Platform.Interrupt.SaveAndDisable();
        Native.Out8(0x70, 0x0A);
        rtcRegisterA = Native.In8(0x71);
        Native.Out8(0x70, 0x0B);
        rtcRegisterB = Native.In8(0x71);
        Native.Out8(0x70, 0x0A);
        Native.Out8(0x71, (byte)((rtcRegisterA & 0xF0) | 0x0A));
        Native.Out8(0x70, 0x0C);
        Native.In8(0x71);
        Native.Out8(0x70, 0x0B);
        Native.Out8(0x71, (byte)(rtcRegisterB | 0x40));
        Platform.Interrupt.Restore(state);
    }

    private static void StopRtcInterrupts()
    {
        var state = Platform.Interrupt.SaveAndDisable();
        Native.Out8(0x70, 0x0B);
        Native.Out8(0x71, rtcRegisterB);
        Native.Out8(0x70, 0x0A);
        Native.Out8(0x71, rtcRegisterA);
        Native.Out8(0x70, 0x0C);
        Native.In8(0x71);
        Platform.Interrupt.Restore(state);
    }

    private static void VerifyDeviceDispatch(int processor)
    {
        if (processor == 0)
        {
            Interlocked.Exchange(ref deviceDispatchStarted, 1);
            for (var index = 0; index < 10000; index++)
                Native.Int(SyntheticVector);
            while (Interlocked.CompareExchange(ref deviceDispatchFinished, 0, 0) == 0)
                Platform.Scheduler.Yield();
            StopRtcInterrupts();
            deviceService.ReleaseInterruptHandler(interruptTestDevice);
            deviceService.ReleaseInterruptHandler(interruptTimerDevice);
            var calls = Interlocked.CompareExchange(ref deviceDispatchCalls, 0, 0);
            Native.Int(SyntheticVector);
            var callsAfterRelease = Interlocked.CompareExchange(ref deviceDispatchCalls, 0, 0);
            var timerCalls = Interlocked.CompareExchange(ref deviceTimerCalls, 0, 0);
            var badState = Interlocked.CompareExchange(ref deviceDispatchBadState, 0, 0);
            if (calls < 10000 || callsAfterRelease != calls || timerCalls == 0 || badState != 0)
            {
                Debug.WriteLine("##FAIL## device dispatch calls: ", (ulong)calls);
                Debug.WriteLine("##FAIL## device dispatch calls after release: ", (ulong)callsAfterRelease);
                Debug.WriteLine("##FAIL## device timer calls: ", (ulong)timerCalls);
                Debug.WriteLine("##FAIL## device dispatch bad interrupt state: ", (ulong)badState);
                Debug.Fatal();
            }
            Interlocked.Exchange(ref deviceDispatchVerified, 1);
        }
        else if (processor == 1)
        {
            while (Interlocked.CompareExchange(ref deviceDispatchStarted, 0, 0) == 0)
                Platform.Scheduler.Yield();
            for (var index = 0; index < 128; index++)
            {
                deviceService.AddInterruptHandler(interruptDynamicDevice);
                deviceService.ReleaseInterruptHandler(interruptDynamicDevice);
            }
            Interlocked.Exchange(ref deviceDispatchFinished, 1);
        }
    }

    private static void VerifyKeyboardQueue(int processor)
    {
        const int samples = 20000;
        if (processor == 0)
        {
            for (var index = 0; index < samples; index++)
                while (!KeyboardQueue.TryEnqueue((byte)(index % 251)))
                    Native.Pause();
        }
        else if (processor == 1)
        {
            for (var index = 0; index < samples; index++)
            {
                byte value;
                while (!KeyboardQueue.TryDequeue(out value))
                    Native.Pause();
                if (value != (byte)(index % 251))
                {
                    Debug.WriteLine("##FAIL## keyboard queue order");
                    Debug.Fatal();
                }
            }
            if (KeyboardQueue.TryDequeue(out _))
                Debug.Fatal();
            Interlocked.Exchange(ref keyboardQueueVerified, 1);
        }
    }

    private static void VerifyInterruptQueue(int processor)
    {
        const int baseIrq = 4096;
        const int perProcessor = 32;
        Interlocked.Increment(ref interruptQueueReady);
        while (Interlocked.CompareExchange(ref interruptQueueReady, 0, 0) != processorCount)
            Native.Pause();
        for (var index = 0; index < perProcessor; index++)
        {
            var irq = (uint)(baseIrq + processor * perProcessor + index);
            InterruptQueue.Enqueue(irq);
            InterruptQueue.Enqueue(irq);
        }
        Interlocked.Increment(ref interruptQueuePublished);
        while (Interlocked.CompareExchange(ref interruptQueuePublished, 0, 0) != processorCount)
            Native.Pause();
        if (processor != 0)
            return;

        var seen = new byte[processorCount * perProcessor];
        var received = 0;
        int entry;
        while ((entry = InterruptQueue.Dequeue()) != -1)
        {
            if (entry < baseIrq || entry >= baseIrq + seen.Length)
                continue;
            var index = entry - baseIrq;
            if (++seen[index] > 2)
            {
                Debug.WriteLine("##FAIL## unexpected interrupt queue entry");
                Debug.Fatal();
            }
            received++;
        }
        if (received != seen.Length * 2)
        {
            Debug.WriteLine("##FAIL## missing interrupt queue entry");
            Debug.Fatal();
        }
        InterruptQueue.Enqueue(baseIrq);
        InterruptQueue.Enqueue(baseIrq + 1);
        if (InterruptQueue.Dequeue() != baseIrq)
            Debug.Fatal();
        InterruptQueue.Enqueue(baseIrq);
        if (InterruptQueue.Dequeue() != baseIrq + 1 || InterruptQueue.Dequeue() != baseIrq)
            Debug.Fatal();
        Interlocked.Exchange(ref interruptQueueVerified, 1);
    }

    private static void VerifyConcurrentThreadCreation(int processor)
    {
        Interlocked.Increment(ref creatorsReady);
        while (Interlocked.CompareExchange(ref creatorsReady, 0, 0) != processorCount)
            Native.Pause();

        var first = processor * ThreadsPerProcessor;
        for (var index = 0; index < ThreadsPerProcessor; index++)
            createdThreadSlots[first + index] = Scheduler.CreateThreadOnProcessor(CreatedThread, processor);

        Interlocked.Increment(ref creatorsFinished);
        while (Interlocked.CompareExchange(ref creatorsFinished, 0, 0) != processorCount ||
            Interlocked.CompareExchange(ref createdThreadsRan, 0, 0) != createdThreadSlots.Length)
            Platform.Scheduler.Yield();

        for (var index = first; index < first + ThreadsPerProcessor; index++)
        {
            if (!Scheduler.TryGetThread(createdThreadSlots[index], out var thread) ||
                thread.StackTop.ToUInt32() - thread.StackBottom.ToUInt32() != Page.Size * 8)
            {
                Debug.WriteLine("##FAIL## created thread stack");
                Debug.Fatal();
            }
            while (thread.Status != ThreadStatus.Terminated)
                Platform.Scheduler.Yield();
            for (var other = 0; other < createdThreadSlots.Length; other++)
            {
                if (index == other)
                    continue;
                if (!Scheduler.TryGetThread(createdThreadSlots[other], out var peer) ||
                    thread.Index == peer.Index || thread.ID == peer.ID ||
                    (thread.StackBottom < peer.StackTop && peer.StackBottom < thread.StackTop))
                {
                    Debug.WriteLine("##FAIL## duplicate thread slot, identity or stack");
                    Debug.Fatal();
                }
            }
        }
        Interlocked.Increment(ref threadCreationVerified);
    }

    private static void CreatedThread()
    {
        Interlocked.Increment(ref createdThreadsRan);
    }

    private static void VerifyRecyclableThreads(int processor)
    {
        while (Interlocked.CompareExchange(ref threadCreationVerified, 0, 0) != processorCount ||
            Interlocked.CompareExchange(ref recycleTurn, 0, 0) != processor)
            Platform.Scheduler.Yield();

        Mosa.Kernel.BareMetal.Thread previous = null;
        SystemCallRequest previousRequest = null;
        for (var round = 0; round < 4; round++)
        {
            var thread = Scheduler.CreateRecyclableThreadOnProcessor(RecyclableThread, processor);
            if (previous != null && (thread.Index != previous.Index || thread == previous || thread.ID == previous.ID ||
                thread.StackBottom != previous.StackBottom || previous.Status != ThreadStatus.Terminated ||
                Scheduler.TryRecycleThread(previous) || Scheduler.TryCompleteSystemCall(previousRequest, null)))
            {
                Debug.WriteLine("##FAIL## recyclable thread identity");
                Debug.Fatal();
            }
            if (previous != null)
            {
                for (var page = 0u; page < 8; page++)
                {
                    if (thread.StackBottom.Load32(page * Page.Size) != 0)
                    {
                        Debug.WriteLine("##FAIL## recycled stack not cleared");
                        Debug.Fatal();
                    }
                }
            }
            while (thread.Status != ThreadStatus.Terminated)
                Platform.Scheduler.Yield();
            for (var page = 0u; page < 8; page++)
                thread.StackBottom.Store32(page * Page.Size, 0xC0FFEE00u + page);
            if (!Scheduler.TryRecycleThread(thread) || Scheduler.TryRecycleThread(thread))
            {
                Debug.WriteLine("##FAIL## recycle terminated thread");
                Debug.Fatal();
            }
            previous = thread;
            previousRequest = recyclableRequests[processor];
        }
        var legacy = Scheduler.CreateThreadOnProcessor(RecyclableThread, processor);
        if (legacy == previous.Index)
        {
            Debug.WriteLine("##FAIL## recyclable slot reused for legacy thread");
            Debug.Fatal();
        }
        if (!Scheduler.TryGetThread(legacy, out var legacyThread))
            Debug.Fatal();
        while (legacyThread.Status != ThreadStatus.Terminated)
            Platform.Scheduler.Yield();
        if (Scheduler.TryRecycleThread(legacyThread))
            Debug.Fatal();
        Interlocked.Increment(ref recycleTurn);
        while (Interlocked.CompareExchange(ref recycleTurn, 0, 0) != processorCount)
            Platform.Scheduler.Yield();

        for (var round = 1; round <= 3; round++)
        {
            var thread = Scheduler.CreateRecyclableThreadOnProcessor(RecyclableThread, processor);
            recyclableThreads[processor] = thread;
            Interlocked.Increment(ref recyclablePublished);
            while (Interlocked.CompareExchange(ref recyclablePublished, 0, 0) < round * processorCount)
                Platform.Scheduler.Yield();
            for (var other = 0; other < processorCount; other++)
            {
                var peer = recyclableThreads[other];
                if (other != processor && (thread == peer || thread.Index == peer.Index || thread.ID == peer.ID ||
                    (thread.StackBottom < peer.StackTop && peer.StackBottom < thread.StackTop)))
                {
                    Debug.WriteLine("##FAIL## concurrent recyclable thread identity");
                    Debug.Fatal();
                }
            }
            Interlocked.Increment(ref recyclableChecked);
            while (Interlocked.CompareExchange(ref recyclableChecked, 0, 0) < round * processorCount ||
                thread.Status != ThreadStatus.Terminated)
                Platform.Scheduler.Yield();
            if (!Scheduler.TryRecycleThread(thread))
                Debug.Fatal();
            Interlocked.Increment(ref recyclableReaped);
            while (Interlocked.CompareExchange(ref recyclableReaped, 0, 0) < round * processorCount)
                Platform.Scheduler.Yield();
        }
        Interlocked.Increment(ref recyclingVerified);
    }

    private static void RecyclableThread()
    {
        var processor = Platform.Scheduler.GetProcessorIndex();
        var request = Scheduler.BeginSystemCall();
        recyclableRequests[processor] = request;
        if (!Scheduler.TryCompleteSystemCall(request, Gate) || Scheduler.WaitSystemCall(request) != Gate)
        {
            Debug.WriteLine("##FAIL## recyclable thread request");
            Debug.Fatal();
        }
        Interlocked.Increment(ref recyclableThreadsRan);
    }

    private static void VerifyCrossCoreSystemCall(int processor)
    {
        syscallSlots[processor] = Scheduler.CreateThreadOnProcessor(SystemCallSleeper, processor);
        Interlocked.Increment(ref syscallsCreated);
        while (Interlocked.CompareExchange(ref syscallsCreated, 0, 0) != processorCount)
            Platform.Scheduler.Yield();

        var target = (processor + 1) % processorCount;
        if (!Scheduler.TryGetThread(syscallSlots[target], out var thread))
        {
            Debug.WriteLine("##FAIL## missing syscall sleeper");
            Debug.Fatal();
        }
        while (Interlocked.CompareExchange(ref syscallPhase[target], 0, 0) != 1)
            Platform.Scheduler.Yield();
        var first = syscallRequests[target];
        if (!Scheduler.TryCompleteSystemCall(first, syscallResponses[target]) ||
            Scheduler.TryCompleteSystemCall(first, null))
        {
            Debug.WriteLine("##FAIL## early or duplicate syscall completion");
            Debug.Fatal();
        }
        Interlocked.Exchange(ref syscallPhase[target], 2);
        while (Interlocked.CompareExchange(ref syscallPhase[target], 0, 0) != 3)
            Platform.Scheduler.Yield();
        if (Scheduler.TryCompleteSystemCall(first, syscallResponses[target]))
        {
            Debug.WriteLine("##FAIL## stale syscall completion");
            Debug.Fatal();
        }
        while (thread.Status != ThreadStatus.Sleeping)
            Platform.Scheduler.Yield();
        if (Scheduler.TryCompleteSystemCall(first, syscallResponses[target]) || thread.Status != ThreadStatus.Sleeping)
        {
            Debug.WriteLine("##FAIL## stale request woke a later call");
            Debug.Fatal();
        }
        var second = syscallRequests[target];
        if (!Scheduler.TryCompleteSystemCall(second, null) || Scheduler.TryCompleteSystemCall(second, null))
        {
            Debug.WriteLine("##FAIL## sleeping syscall completion");
            Debug.Fatal();
        }
        while (Interlocked.CompareExchange(ref syscallPhase[target], 0, 0) != 4)
            Platform.Scheduler.Yield();
        while (thread.Status != ThreadStatus.Sleeping)
            Platform.Scheduler.Yield();
        var third = syscallRequests[target];
        if (Scheduler.TryCompleteSystemCall(second, syscallResponses[target]) ||
            !Scheduler.TryCompleteSystemCall(third, syscallResponses[target]))
        {
            Debug.WriteLine("##FAIL## subsequent syscall token");
            Debug.Fatal();
        }
        while (Interlocked.CompareExchange(ref syscallsCompleted, 0, 0) != processorCount)
            Platform.Scheduler.Yield();
    }

    private static void SystemCallSleeper()
    {
        var processor = Platform.Scheduler.GetProcessorIndex();
        var first = Scheduler.BeginSystemCall();
        syscallRequests[processor] = first;
        Interlocked.Exchange(ref syscallPhase[processor], 1);
        while (Interlocked.CompareExchange(ref syscallPhase[processor], 0, 0) != 2)
            Platform.Scheduler.Yield();
        if (Scheduler.WaitSystemCall(first) != syscallResponses[processor])
        {
            Debug.WriteLine("##FAIL## cross-core syscall return");
            Debug.Fatal();
        }
        var second = Scheduler.BeginSystemCall();
        syscallRequests[processor] = second;
        Interlocked.Exchange(ref syscallPhase[processor], 3);
        if (Scheduler.WaitSystemCall(second) != null)
        {
            Debug.WriteLine("##FAIL## stale syscall return");
            Debug.Fatal();
        }
        var third = Scheduler.BeginSystemCall();
        syscallRequests[processor] = third;
        Interlocked.Exchange(ref syscallPhase[processor], 4);
        if (Scheduler.WaitSystemCall(third) != syscallResponses[processor])
        {
            Debug.WriteLine("##FAIL## subsequent syscall return");
            Debug.Fatal();
        }
        Interlocked.Increment(ref syscallsCompleted);
    }

    private static ServiceIdentification ServiceId(int processor) => new((uint)(0x100 + processor), 1, 0);

    private static void VerifyServiceCalls(int processor)
    {
        Scheduler.CreateThreadOnProcessor(ServiceClient, processor);
        var target = (processor + 1) % processorCount;
        var endpoint = serviceEndpoints[target];
        for (var round = 0; round < 2; round++)
        {
            Message message;
            while (!endpoint.TryReceive(out message))
                Platform.Scheduler.Yield();
            if (message.Data != syscallResponses[target] || message.Request == null ||
                !Scheduler.TryCompleteSystemCall(message.Request, round == 0 ? syscallResponses[target] : null) ||
                Scheduler.TryCompleteSystemCall(message.Request, null))
            {
                Debug.WriteLine("##FAIL## IPC request or completion");
                Debug.Fatal();
            }
        }
        Interlocked.Increment(ref servicesVerified);
        while (Interlocked.CompareExchange(ref serviceClientsCompleted, 0, 0) != processorCount)
            Platform.Scheduler.Yield();
    }

    private static void ServiceClient()
    {
        var processor = Platform.Scheduler.GetProcessorIndex();
        var id = ServiceId(processor);
        if (SystemCall.TrySend(new ServiceIdentification(0xFFFF, 1, 0), null, out _) ||
            SystemCall.Send(id, syscallResponses[processor]) != syscallResponses[processor] ||
            !SystemCall.TrySend(id, syscallResponses[processor], out var response) || response != null)
        {
            Debug.WriteLine("##FAIL## IPC service response");
            Debug.Fatal();
        }
        Interlocked.Increment(ref serviceClientsCompleted);
    }

    private static void VerifyServiceClosure(int processor)
    {
        var first = processor * 2;
        closingClientSlots[first] = Scheduler.CreateThreadOnProcessor(ClosingServiceClient, processor);
        closingClientSlots[first + 1] = Scheduler.CreateThreadOnProcessor(ClosingServiceClient, processor);
        Interlocked.Increment(ref closingClientsCreated);
        while (Interlocked.CompareExchange(ref closingClientsCreated, 0, 0) != processorCount)
            Platform.Scheduler.Yield();

        var target = (processor + 1) % processorCount;
        var endpoint = serviceEndpoints[target];
        Message delivered;
        while (!endpoint.TryReceive(out delivered))
            Platform.Scheduler.Yield();
        if (!Scheduler.TryGetThread(closingClientSlots[target * 2], out var firstClient))
            Debug.Fatal();
        if (!Scheduler.TryGetThread(closingClientSlots[target * 2 + 1], out var secondClient))
            Debug.Fatal();
        while (firstClient.Status != ThreadStatus.Sleeping || secondClient.Status != ThreadStatus.Sleeping)
            Platform.Scheduler.Yield();
        if (!endpoint.TryClose() || endpoint.TryClose() || endpoint.TryReceive(out _) ||
            Scheduler.TryCompleteSystemCall(delivered.Request, null) ||
            !SystemCall.TryRegisterService(ServiceId(target), out var replacement) || endpoint.TryClose() ||
            !replacement.TryClose())
        {
            Debug.WriteLine("##FAIL## service closure or replacement");
            Debug.Fatal();
        }
        Interlocked.Increment(ref serviceClosuresVerified);
        while (Interlocked.CompareExchange(ref closedClientsCompleted, 0, 0) != processorCount * 2)
            Platform.Scheduler.Yield();
    }

    private static void ClosingServiceClient()
    {
        var processor = Platform.Scheduler.GetProcessorIndex();
        if (SystemCall.TrySend(ServiceId(processor), null, out var response) || response != null)
        {
            Debug.WriteLine("##FAIL## service closure did not cancel caller");
            Debug.Fatal();
        }
        Interlocked.Increment(ref closedClientsCompleted);
    }

    private static void VerifyShootdowns(int processor)
    {
        for (var round = 1; round <= processorCount * 4; round++)
        {
            var owner = (round - 1) % processorCount;
            var next = round & 1;
            var expected = 0x12340000u + (uint)round;
            if (processor == owner)
            {
                shootdownAliases[next].Store32(0, expected);
                Interlocked.Exchange(ref shootdownPrepared, round);
            }
            while (Interlocked.CompareExchange(ref shootdownPrepared, 0, 0) < round)
                Native.Pause();

            var primed = shootdownPage.Load32();
            if (primed == expected)
            {
                Debug.WriteLine("##FAIL## shootdown page was not primed with the old frame");
                Debug.Fatal();
            }
            Interlocked.Increment(ref shootdownPrimed);
            while (Interlocked.CompareExchange(ref shootdownPrimed, 0, 0) < round * processorCount)
                Native.Pause();

            if (processor == owner)
            {
                PageTable.MapVirtualAddressToPhysical(shootdownPage, shootdownFrames[next]);
                shootdownAliases[next ^ 1].Store32(0, 0xDEADBEEF);
                Interlocked.Exchange(ref shootdownPublished, round);
            }
            while (Interlocked.CompareExchange(ref shootdownPublished, 0, 0) < round)
                Native.Pause();
            if (shootdownPage.Load32() != expected)
            {
                Debug.WriteLine("##FAIL## stale translation after acknowledged shootdown");
                Debug.Fatal();
            }
            Interlocked.Increment(ref shootdownChecked);
            while (Interlocked.CompareExchange(ref shootdownChecked, 0, 0) < round * processorCount)
                Native.Pause();
        }

        for (var round = 1; round <= processorCount; round++)
        {
            var owner = round - 1;
            if (processor == owner)
            {
                shootdownAliases[0].Store32(0, 0xCAFEBABE);
                Interlocked.Exchange(ref unmapPrepared, round);
            }
            while (Interlocked.CompareExchange(ref unmapPrepared, 0, 0) < round)
                Native.Pause();
            if (shootdownPage.Load32() != 0xCAFEBABE)
            {
                Debug.WriteLine("##FAIL## unmap translation was not primed");
                Debug.Fatal();
            }
            Interlocked.Increment(ref unmapPrimed);
            while (Interlocked.CompareExchange(ref unmapPrimed, 0, 0) < round * processorCount)
                Native.Pause();
            if (processor == owner)
            {
                var counters = Platform.PageTable.GetTlbShootdownCounters();
                if (counters == null || counters.ProcessorCount != processorCount)
                    Debug.Fatal();
                for (var slot = 0; slot < processorCount; slot++)
                {
                    unmapRequests[slot] = counters.GetRequests(slot, TlbShootdownOperation.Unmap);
                    unmapAcknowledgements[slot] = counters.GetAcknowledgements(slot, TlbShootdownOperation.Unmap);
                }
                PageTable.MapVirtualAddressToPhysical(shootdownPage, shootdownFrames[0], false);
                for (var slot = 0; slot < processorCount; slot++)
                {
                    if (counters.GetRequests(slot, TlbShootdownOperation.Unmap) != unchecked(unmapRequests[slot] + 1) ||
                        counters.GetAcknowledgements(slot, TlbShootdownOperation.Unmap) != unchecked(unmapAcknowledgements[slot] + 1))
                    {
                        Debug.WriteLine("##FAIL## unmap shootdown counter mismatch");
                        Debug.Fatal();
                    }
                    Debug.WriteLineM1("I", "memory", "tlb.unmap_confirmed", "round", (ulong)round, "slot", (ulong)slot);
                    Debug.WriteLineM1("I", "memory", "tlb.unmap_requests", "slot", (ulong)slot, "count", counters.GetRequests(slot, TlbShootdownOperation.Unmap));
                    Debug.WriteLineM1("I", "memory", "tlb.unmap_acknowledgements", "slot", (ulong)slot, "count", counters.GetAcknowledgements(slot, TlbShootdownOperation.Unmap));
                }
                shootdownAliases[0].Store32(0, 0xDEADBEEF);
                Interlocked.Exchange(ref unmapPublished, round);
            }
            while (Interlocked.CompareExchange(ref unmapPublished, 0, 0) < round)
                Native.Pause();
            if (shootdownPage.Load32() != 0)
            {
                Debug.WriteLine("##FAIL## stale translation after acknowledged unmap");
                Debug.Fatal();
            }
            Interlocked.Increment(ref unmapChecked);
            while (Interlocked.CompareExchange(ref unmapChecked, 0, 0) < round * processorCount)
                Native.Pause();
            if (processor == owner)
            {
                var faultFrame = PageTable.GetPhysicalAddressFromVirtual(shootdownPage);
                if (faultFrame.IsNull || faultFrame == shootdownFrames[0] || faultFrame == shootdownFrames[1])
                {
                    Debug.WriteLine("##FAIL## unmap fault frame invalid");
                    Debug.Fatal();
                }
                PageTable.MapVirtualAddressToPhysical(shootdownPage, shootdownFrames[0]);
                PageFrameAllocator.Release(faultFrame, 1);
                Interlocked.Exchange(ref unmapRestored, round);
            }
            while (Interlocked.CompareExchange(ref unmapRestored, 0, 0) < round)
                Native.Pause();
        }

        if (processor == 0)
        {
            shootdownAliases[0].Store32(0, 0x13572468);
            shootdownAliases[1].Store32(0, 0x24681357);
        }
        Interlocked.Increment(ref shootdownConcurrentReady);
        while (Interlocked.CompareExchange(ref shootdownConcurrentReady, 0, 0) < processorCount)
            Native.Pause();
        var interruptState = InterruptState.SaveAndDisable();
        for (var round = 0; round < 16; round++)
        {
            var next = round & 1;
            PageTable.MapVirtualAddressToPhysical(shootdownPrivatePages[processor], shootdownFrames[next]);
            var expected = next == 0 ? 0x13572468u : 0x24681357u;
            if (shootdownPrivatePages[processor].Load32() != expected)
            {
                Debug.WriteLine("##FAIL## concurrent shootdown mapping");
                Debug.Fatal();
            }
        }
        InterruptState.Restore(interruptState);
        Interlocked.Increment(ref shootdownConcurrentDone);
        while (Interlocked.CompareExchange(ref shootdownConcurrentDone, 0, 0) < processorCount)
            Native.Pause();

        if (processor == 0)
        {
            lock (Gate)
            {
                Interlocked.Exchange(ref shootdownMonitorHeld, 1);
                while (Interlocked.CompareExchange(ref shootdownMonitorAttempting, 0, 0) == 0)
                    Native.Pause();
                PageTable.MapVirtualAddressToPhysical(shootdownPrivatePages[0], shootdownFrames[1]);
            }
        }
        else if (processor == 1)
        {
            while (Interlocked.CompareExchange(ref shootdownMonitorHeld, 0, 0) == 0)
                Native.Pause();
            var state = InterruptState.SaveAndDisable();
            Interlocked.Exchange(ref shootdownMonitorAttempting, 1);
            lock (Gate)
            {
                var after = InterruptState.SaveAndDisable();
                if ((after & 0x200) != 0)
                {
                    Debug.WriteLine("##FAIL## monitor contention enabled interrupts");
                    Debug.Fatal();
                }
            }
            InterruptState.Restore(state);
            Interlocked.Exchange(ref shootdownMonitorDone, 1);
        }
        while (Interlocked.CompareExchange(ref shootdownMonitorDone, 0, 0) == 0)
            Native.Pause();
    }

    private static void VerifyPhysicalAliasSnapshot()
    {
        var aliases = new ulong[64];
        var tooSmall = new ulong[1];
        var physical = shootdownFrames[0];
        var protectedPage = shootdownPrivatePages[0];
        if (!PageTable.SetPageAccessible(protectedPage, false))
            Debug.Fatal();

        var valid = PageTable.TryGetPhysicalAliases(physical, aliases, out var count);
        var foundShared = false;
        var foundPrivate = false;
        var foundProtected = false;
        var foundIdentity = false;
        for (var index = 0; index < count; index++)
        {
            foundShared |= aliases[index] == shootdownPage.ToUInt64();
            foundPrivate |= aliases[index] == shootdownAliases[0].ToUInt64();
            foundProtected |= aliases[index] == protectedPage.ToUInt64();
            foundIdentity |= aliases[index] == physical.ToUInt64();
        }

        var identityMapped = PageTable.GetPhysicalAddressFromVirtual(physical) == physical;
        valid &= foundShared && foundPrivate && foundProtected && (!identityMapped || foundIdentity) &&
            !PageTable.TryGetPhysicalAliases(physical, tooSmall, out var incompleteCount) && incompleteCount == 0 &&
            !PageTable.TryGetPhysicalAliases(physical + 1, aliases, out var invalidCount) && invalidCount == 0;
        if (!PageTable.SetPageAccessible(protectedPage, true) || !valid)
        {
            Debug.WriteLine("##FAIL## x86 physical alias snapshot");
            Debug.Fatal();
        }
        Debug.WriteLine("x86.alias_snapshot passed");
    }

    [NoSafePoint]
    private static void VerifyPollPageProtection(int processor)
    {
        var state = InterruptState.SaveAndDisable();
        Interlocked.Increment(ref protectReady);
        while (Interlocked.CompareExchange(ref protectReady, 0, 0) != processorCount)
        {
            Platform.Interrupt.ServicePendingShootdown();
            Native.Pause();
        }

        if (processor == 0)
        {
            var counters = Platform.PageTable.GetTlbShootdownCounters();
            if (counters == null || counters.ProcessorCount != processorCount)
                Debug.Fatal();
            for (var slot = 0; slot < processorCount; slot++)
            {
                unmapRequests[slot] = counters.GetRequests(slot, TlbShootdownOperation.Protect);
                unmapAcknowledgements[slot] = counters.GetAcknowledgements(slot, TlbShootdownOperation.Protect);
            }

            if (!Mosa.Kernel.BareMetal.GC.GCPollPage.Unmap())
            {
                Debug.WriteLine("##FAIL## poll-page protection operation failed");
                Debug.Fatal();
            }
            for (var slot = 0; slot < processorCount; slot++)
            {
                if (counters.GetRequests(slot, TlbShootdownOperation.Protect) != unchecked(unmapRequests[slot] + 1) ||
                    counters.GetAcknowledgements(slot, TlbShootdownOperation.Protect) != unchecked(unmapAcknowledgements[slot] + 1))
                    protectMismatch = 1;
            }
            if (!Mosa.Kernel.BareMetal.GC.GCPollPage.Map())
            {
                Debug.WriteLine("##FAIL## poll-page restoration operation failed");
                Debug.Fatal();
            }
            for (var slot = 0; slot < processorCount; slot++)
            {
                if (counters.GetRequests(slot, TlbShootdownOperation.Protect) != unchecked(unmapRequests[slot] + 2) ||
                    counters.GetAcknowledgements(slot, TlbShootdownOperation.Protect) != unchecked(unmapAcknowledgements[slot] + 2))
                    protectMismatch = 1;
                unmapRequests[slot] = counters.GetRequests(slot, TlbShootdownOperation.Protect);
                unmapAcknowledgements[slot] = counters.GetAcknowledgements(slot, TlbShootdownOperation.Protect);
            }

            var page = shootdownPrivatePages[0];
            var physical = PageTable.GetPhysicalAddressFromVirtual(page);
            if (physical.IsNull || PageTable.SetPageAccessible(page + 1, false) || !PageTable.SetPageAccessible(page, false) ||
                PageTable.SetPageAccessible(page, false) || !PageTable.GetPhysicalAddressFromVirtual(page).IsNull ||
                !PageTable.SetPageAccessible(page, true) || PageTable.SetPageAccessible(page, true) ||
                PageTable.GetPhysicalAddressFromVirtual(page) != physical || page.Load32() != 0x24681357)
            {
                Debug.WriteLine("##FAIL## explicit page protection operation");
                Debug.Fatal();
            }
            for (var slot = 0; slot < processorCount; slot++)
            {
                if (counters.GetRequests(slot, TlbShootdownOperation.Protect) != unchecked(unmapRequests[slot] + 2) ||
                    counters.GetAcknowledgements(slot, TlbShootdownOperation.Protect) != unchecked(unmapAcknowledgements[slot] + 2))
                    protectMismatch = 1;
            }
            Interlocked.Exchange(ref protectReleased, 1);
        }
        else
        {
            while (Interlocked.CompareExchange(ref protectReleased, 0, 0) == 0)
            {
                Platform.Interrupt.ServicePendingShootdown();
                Native.Pause();
            }
        }

        InterruptState.Restore(state);
        if (processor == 0)
        {
            if (protectMismatch != 0)
            {
                Debug.WriteLine("##FAIL## poll-page protection shootdown counter mismatch");
                Debug.Fatal();
            }
            var counters = Platform.PageTable.GetTlbShootdownCounters();
            for (var slot = 0; slot < processorCount; slot++)
            {
                Debug.WriteLineM1("I", "memory", "tlb.protect_confirmed", "slot", (ulong)slot);
                Debug.WriteLineM1("I", "memory", "tlb.protect_requests", "slot", (ulong)slot, "count", counters.GetRequests(slot, TlbShootdownOperation.Protect));
                Debug.WriteLineM1("I", "memory", "tlb.protect_acknowledgements", "slot", (ulong)slot, "count", counters.GetAcknowledgements(slot, TlbShootdownOperation.Protect));
            }
        }
    }

    private static void Peer()
    {
        var processor = Platform.Scheduler.GetProcessorIndex();
        if (processor < 0 || processor >= processorCount)
        {
            Debug.WriteLine("##FAIL## invalid peer processor");
            Debug.Fatal();
        }
        var preemptionState = extendedStates[processor + processorCount];
        ExtendedState.Save((preemptionState + 1024).ToUInt32());
        for (var round = 1; round <= 8; round++)
        {
            while (Interlocked.CompareExchange(ref preemptionReady[processor], 0, 0) < round)
                Platform.Scheduler.Yield();
            ExtendedState.Restore(preemptionState.ToUInt32());
            Interlocked.Exchange(ref preemptionPeer[processor], round);
            while (Interlocked.CompareExchange(ref preemptionAcknowledged[processor], 0, 0) < round)
                Native.Pause();
            ExtendedState.Save((preemptionState + 512).ToUInt32());
            VerifyCapturedExtendedState(processor + processorCount);
        }
        ExtendedState.Restore((preemptionState + 1024).ToUInt32());
        while (Interlocked.CompareExchange(ref monitorReady[processor], 0, 0) == 0)
            Platform.Scheduler.Yield();
        var rejected = false;
        try
        {
            Monitor.Exit(monitorGates[processor]);
        }
        catch (SynchronizationLockException)
        {
            rejected = true;
        }
        if (!rejected)
        {
            Debug.WriteLine("##FAIL## monitor accepted wrong owner");
            Debug.Fatal();
        }
        Interlocked.Exchange(ref monitorAttempted[processor], 1);
        lock (monitorGates[processor])
        {
            if (Interlocked.CompareExchange(ref monitorReleased[processor], 0, 0) != 1)
            {
                Debug.WriteLine("##FAIL## monitor released prematurely");
                Debug.Fatal();
            }
            Interlocked.Exchange(ref monitorCompleted[processor], 1);
        }
        var savedValue = processor * 1000 + 23;
        for (var round = 1; round <= SwitchRounds; round++)
        {
            while (Interlocked.CompareExchange(ref peerReady[processor], 0, 0) != round)
                Platform.Scheduler.Yield();
            if (savedValue != processor * 1000 + 23)
            {
                Debug.WriteLine("##FAIL## scheduler corrupted peer state");
                Debug.Fatal();
            }
            Interlocked.Exchange(ref peerRan[processor], round);
            VerifyExtendedState(processor + processorCount);
        }
        Interlocked.Increment(ref extendedStatesVerified);
    }

    private static void VerifyMonitorOwner(int processor)
    {
        if (!Scheduler.TryGetThread(workerSlots[processor], out var worker) || worker.OwnedMonitorCount != 0)
        {
            Debug.WriteLine("##FAIL## initial monitor ownership count");
            Debug.Fatal();
        }
        var secondGate = new object();
        lock (monitorGates[processor])
        {
            if (worker.OwnedMonitorCount != 1)
                Debug.Fatal();
            lock (monitorGates[processor])
            {
                if (worker.OwnedMonitorCount != 1)
                    Debug.Fatal();
                lock (secondGate)
                {
                    if (worker.OwnedMonitorCount != 2)
                        Debug.Fatal();
                }
                if (worker.OwnedMonitorCount != 1)
                    Debug.Fatal();
                Interlocked.Exchange(ref monitorReady[processor], 1);
                while (Interlocked.CompareExchange(ref monitorAttempted[processor], 0, 0) == 0)
                    Platform.Scheduler.Yield();
                Platform.Scheduler.Yield();
            }
            Platform.Scheduler.Yield();
            if (Interlocked.CompareExchange(ref monitorCompleted[processor], 0, 0) != 0)
            {
                Debug.WriteLine("##FAIL## recursive monitor released early");
                Debug.Fatal();
            }
            Interlocked.Exchange(ref monitorReleased[processor], 1);
        }
        if (worker.OwnedMonitorCount != 0)
            Debug.Fatal();
        while (Interlocked.CompareExchange(ref monitorCompleted[processor], 0, 0) == 0)
            Platform.Scheduler.Yield();
        var abandoned = Scheduler.CreateRecyclableThreadOnProcessor(AbandonMonitor, processor);
        while (abandoned.Status != ThreadStatus.Terminated)
            Platform.Scheduler.Yield();
        if (abandoned.OwnedMonitorCount != 1 || Scheduler.TryRecycleThread(abandoned))
        {
            Debug.WriteLine("##FAIL## retired thread monitor ownership");
            Debug.Fatal();
        }
        var state = InterruptState.SaveAndDisable();
        lock (monitorGates[processor])
        {
            lock (monitorGates[processor])
            {
            }
        }
        var after = InterruptState.SaveAndDisable();
        InterruptState.Restore(state);
        if ((after & 0x200) != 0)
        {
            Debug.WriteLine("##FAIL## monitor enabled interrupts");
            Debug.Fatal();
        }
        if (worker.OwnedMonitorCount != 0)
            Debug.Fatal();
        Interlocked.Increment(ref monitorsVerified);
    }

    private static void AbandonMonitor()
    {
        var processor = Platform.Scheduler.GetProcessorIndex();
        Monitor.Enter(abandonedMonitorGates[processor]);
    }

    private static void VerifyExtendedState(int index)
    {
        var expected = extendedStates[index];
        var observed = expected + 512;
        var original = expected + 1024;
        ExtendedState.Save(original.ToUInt32());
        ExtendedState.Restore(expected.ToUInt32());
        Native.Int(Mosa.Kernel.BareMetal.x86.InterruptVector.UnitTestSignal);
        Platform.Scheduler.Yield();
        ExtendedState.Save(observed.ToUInt32());
        ExtendedState.Restore(original.ToUInt32());
        VerifyCapturedExtendedState(index);
    }

    private static void VerifyCapturedExtendedState(int index)
    {
        var expected = extendedStates[index];
        var observed = expected + 512;
        if (observed.Load16(0) != expected.Load16(0) || observed.Load16(2) != 0 ||
            observed.Load8(4) != 0xFF || observed.Load32(24) != expected.Load32(24))
        {
            Debug.WriteLine("Extended state index: ", (ulong)index);
            Debug.WriteLine("Expected control: ", (ulong)expected.Load16(0));
            Debug.WriteLine("Observed control: ", (ulong)observed.Load16(0));
            Debug.WriteLine("Observed status: ", (ulong)observed.Load16(2));
            Debug.WriteLine("Observed tag: ", (ulong)observed.Load8(4));
            Debug.WriteLine("Expected MXCSR: ", (ulong)expected.Load32(24));
            Debug.WriteLine("Observed MXCSR: ", (ulong)observed.Load32(24));
            Debug.WriteLine("##FAIL## extended control state");
            Debug.Fatal();
        }
        for (var register = 0u; register < 8; register++)
        {
            for (var offset = 0u; offset < 10; offset++)
            {
                var address = 32 + register * 16 + offset;
                if (observed.Load8(address) != expected.Load8(address))
                {
                    Debug.WriteLine("##FAIL## x87 register state");
                    Debug.Fatal();
                }
            }
        }
        for (var offset = 160u; offset < 288; offset++)
        {
            if (observed.Load8(offset) != expected.Load8(offset))
            {
                Debug.WriteLine("##FAIL## XMM register state");
                Debug.Fatal();
            }
        }
    }

    private static void VerifyPhysicalFrames(int processor)
    {
        if (!AllocatePhysicalFrames(processor))
        {
            Debug.WriteLine("##FAIL## physical frame allocation interrupt state");
            Debug.Fatal();
        }
        Interlocked.Increment(ref framesAllocated);
        while (Interlocked.CompareExchange(ref framesAllocated, 0, 0) != processorCount)
        {
        }
        for (var index = processor * 2; index < processor * 2 + 2; index++)
        {
            var address = physicalPages[index].ToUInt32();
            if (address == 0 || address % Page.Size != 0)
            {
                Debug.WriteLine("##FAIL## invalid physical frame");
                Debug.Fatal();
            }
            for (var other = 0; other < physicalPages.Length; other++)
            {
                if (other != index && physicalPages[other] == physicalPages[index])
                {
                    Debug.WriteLine("##FAIL## duplicate physical frame");
                    Debug.Fatal();
                }
            }
        }
        Interlocked.Increment(ref framesChecked);
        while (Interlocked.CompareExchange(ref framesChecked, 0, 0) != processorCount)
        {
        }
        if (!ReleasePhysicalFrames(processor))
        {
            Debug.WriteLine("##FAIL## physical frame release interrupt state");
            Debug.Fatal();
        }
        Interlocked.Increment(ref framesVerified);
    }

    [NoSafePoint]
    private static bool AllocatePhysicalFrames(int processor)
    {
        const uint interruptFlag = 0x200;
        var original = InterruptState.SaveAndDisable();
        InterruptState.Restore(original);
        physicalPages[processor * 2] = PageFrameAllocator.Allocate();
        var enabled = InterruptState.SaveAndDisable();
        physicalPages[processor * 2 + 1] = PageFrameAllocator.Allocate();
        var disabled = InterruptState.SaveAndDisable();
        InterruptState.Restore(disabled);
        InterruptState.Restore(original);
        return (original & interruptFlag) != 0 && (enabled & interruptFlag) != 0 && (disabled & interruptFlag) == 0;
    }

    [NoSafePoint]
    private static bool ReleasePhysicalFrames(int processor)
    {
        const uint interruptFlag = 0x200;
        var original = InterruptState.SaveAndDisable();
        InterruptState.Restore(original);
        PageFrameAllocator.Release(physicalPages[processor * 2], 1);
        var enabled = InterruptState.SaveAndDisable();
        PageFrameAllocator.Release(physicalPages[processor * 2 + 1], 1);
        var disabled = InterruptState.SaveAndDisable();
        InterruptState.Restore(disabled);
        InterruptState.Restore(original);
        return (original & interruptFlag) != 0 && (enabled & interruptFlag) != 0 && (disabled & interruptFlag) == 0;
    }

    private static void VerifyManualBlocks(int processor)
    {
        for (var index = 0; index < ManualBlocksPerProcessor; index++)
        {
            if (!AllocateManualBlock(processor, index))
            {
                Debug.WriteLine("##FAIL## manual allocation interrupt state");
                Debug.Fatal();
            }
        }
        Interlocked.Increment(ref manualBlocksAllocated);
        while (Interlocked.CompareExchange(ref manualBlocksAllocated, 0, 0) != processorCount)
        {
        }
        for (var index = 0; index < ManualBlocksPerProcessor; index++)
        {
            var slot = processor * ManualBlocksPerProcessor + index;
            var block = manualBlocks[slot];
            var size = (uint)(4096 + index);
            var alignment = 1u << (index % 13);
            var start = block.ToUInt32();
            if (start == 0 || start % alignment != 0 || block.Load32(-4) != size)
            {
                Debug.WriteLine("##FAIL## manual block metadata");
                Debug.Fatal();
            }
            for (var other = 0; other < manualBlocks.Length; other++)
            {
                var otherStart = manualBlocks[other].ToUInt32();
                var otherSize = (uint)(4096 + other % ManualBlocksPerProcessor);
                if (other != slot && start - 4 < otherStart + otherSize && otherStart - 4 < start + size)
                {
                    Debug.WriteLine("##FAIL## overlapping manual blocks");
                    Debug.Fatal();
                }
            }
            for (var offset = 0u; offset < size; offset++)
            {
                if (block.Load8(offset) != (byte)(((uint)processor * 31 + (uint)index + offset) & 0xFF))
                {
                    Debug.WriteLine("##FAIL## manual block contents");
                    Debug.Fatal();
                }
            }
        }
        Interlocked.Increment(ref manualBlocksVerified);
    }

    [NoSafePoint]
    private static bool AllocateManualBlock(int processor, int index)
    {
        const uint interruptFlag = 0x200;
        var original = InterruptState.SaveAndDisable();
        if ((index & 1) == 0)
            InterruptState.Restore(original);
        var size = (uint)(4096 + index);
        var block = VirtualMemoryAllocator.AllocateMemory(size, 1u << (index % 13)).Address;
        var after = InterruptState.SaveAndDisable();
        InterruptState.Restore(original);
        for (var offset = 0u; offset < size; offset++)
        {
            if (block.Load8(offset) != 0)
            {
                Debug.WriteLine("##FAIL## manual block initialization");
                Debug.Fatal();
            }
            block.Store8(offset, (byte)(((uint)processor * 31 + (uint)index + offset) & 0xFF));
        }
        manualBlocks[processor * ManualBlocksPerProcessor + index] = block;
        return (original & interruptFlag) != 0 &&
            ((after & interruptFlag) != 0) == ((index & 1) == 0);
    }

    private static void VerifyManagedObjects(int processor)
    {
        for (var index = 0; index < ObjectsPerProcessor; index++)
        {
            if (!AllocateManagedObject(processor, index))
            {
                Debug.WriteLine("##FAIL## managed allocation interrupt state");
                Debug.Fatal();
            }
        }
        Interlocked.Increment(ref objectsAllocated);
        while (Interlocked.CompareExchange(ref objectsAllocated, 0, 0) != processorCount)
        {
        }
        for (var index = 0; index < ObjectsPerProcessor; index++)
        {
            var slot = processor * ObjectsPerProcessor + index;
            var data = managedObjects[slot];
            if (data == null || data.Length != 4096 + index)
            {
                Debug.WriteLine("##FAIL## managed object length");
                Debug.Fatal();
            }
            for (var other = 0; other < managedObjects.Length; other++)
            {
                if (other != slot && data == managedObjects[other])
                {
                    Debug.WriteLine("##FAIL## duplicate managed object");
                    Debug.Fatal();
                }
            }
            for (var offset = 0; offset < data.Length; offset++)
            {
                if (data[offset] != (byte)((processor * 31 + index + offset) & 0xFF))
                {
                    Debug.WriteLine("##FAIL## managed object contents");
                    Debug.Fatal();
                }
            }
        }
        Interlocked.Increment(ref objectsVerified);
    }

    [NoSafePoint]
    private static bool AllocateManagedObject(int processor, int index)
    {
        const uint interruptFlag = 0x200;
        var original = InterruptState.SaveAndDisable();
        if ((index & 1) == 0)
            InterruptState.Restore(original);
        var data = new byte[4096 + index];
        var after = InterruptState.SaveAndDisable();
        InterruptState.Restore(original);
        for (var offset = 0; offset < data.Length; offset++)
        {
            if (data[offset] != 0)
            {
                Debug.WriteLine("##FAIL## managed object initialization");
                Debug.Fatal();
            }
            data[offset] = (byte)((processor * 31 + index + offset) & 0xFF);
        }
        managedObjects[processor * ObjectsPerProcessor + index] = data;
        return (original & interruptFlag) != 0 &&
            ((after & interruptFlag) != 0) == ((index & 1) == 0);
    }

    private static void VerifyVirtualReservations(int processor)
    {
        if (!ReserveVirtualPages(processor))
        {
            Debug.WriteLine("##FAIL## virtual reservation interrupt state");
            Debug.Fatal();
        }
        Interlocked.Increment(ref reservationsAllocated);
        while (Interlocked.CompareExchange(ref reservationsAllocated, 0, 0) != processorCount)
        {
        }
        for (var index = processor * 2; index < processor * 2 + 2; index++)
        {
            var address = reservedPages[index].ToUInt32();
            if (address == 0 || address % Page.Size != 0)
            {
                Debug.WriteLine("##FAIL## invalid virtual reservation");
                Debug.Fatal();
            }
            for (var other = 0; other < reservedPages.Length; other++)
            {
                if (other != index && reservedPages[other] == reservedPages[index])
                {
                    Debug.WriteLine("##FAIL## duplicate virtual reservation");
                    Debug.Fatal();
                }
            }
        }
        Interlocked.Increment(ref reservationsVerified);
    }

    [NoSafePoint]
    private static bool ReserveVirtualPages(int processor)
    {
        const uint interruptFlag = 0x200;
        var original = InterruptState.SaveAndDisable();
        InterruptState.Restore(original);
        reservedPages[processor * 2] = VirtualPageAllocator.ReservePage();
        var enabled = InterruptState.SaveAndDisable();
        reservedPages[processor * 2 + 1] = VirtualPageAllocator.ReservePage();
        var disabled = InterruptState.SaveAndDisable();
        InterruptState.Restore(disabled);
        InterruptState.Restore(original);
        return (original & interruptFlag) != 0 && (enabled & interruptFlag) != 0 && (disabled & interruptFlag) == 0;
    }

    private static void VerifySharedFaultPages(int processor)
    {
        for (var index = 0; index < (int)PagesPerProcessor; index++)
        {
            var page = sharedFaultPages + (uint)index * Page.Size;
            if (index == 0 && !Platform.PageTable.GetPhysicalAddressFromVirtual(page).IsNull)
            {
                Debug.WriteLine("##FAIL## shared page already mapped");
                Debug.Fatal();
            }
            Interlocked.Increment(ref sharedFaultReady[index]);
            while (Interlocked.CompareExchange(ref sharedFaultReady[index], 0, 0) != processorCount)
            {
            }
            if (index == 0)
            {
                if (processor == 0)
                {
                    sharedFaultBaselineFrames = PageFrameAllocator.UsedPages;
                    Interlocked.Exchange(ref sharedFaultBaselineReady, 1);
                }
                while (Interlocked.CompareExchange(ref sharedFaultBaselineReady, 0, 0) != 1)
                {
                }
            }
            page.Store32((uint)processor * 4, (uint)((processor + 1) * 1000 + index));
            Interlocked.Increment(ref sharedFaultWritten[index]);
            while (Interlocked.CompareExchange(ref sharedFaultWritten[index], 0, 0) != processorCount)
            {
            }
            var physical = Platform.PageTable.GetPhysicalAddressFromVirtual(page);
            if (physical.IsNull || physical.ToUInt32() % Page.Size != 0 ||
                Platform.PageTable.GetPhysicalAddressFromVirtual(page + 127) != physical + 127)
            {
                Debug.WriteLine("##FAIL## shared page translation");
                Debug.Fatal();
            }
            for (var other = 0; other < processorCount; other++)
            {
                if (page.Load32((uint)other * 4) != (uint)((other + 1) * 1000 + index))
                {
                    Debug.WriteLine("##FAIL## shared page contents");
                    Debug.Fatal();
                }
            }
        }
        if (PageFrameAllocator.UsedPages != sharedFaultBaselineFrames + PagesPerProcessor)
        {
            Debug.WriteLine("##FAIL## shared page leaked physical frames");
            Debug.Fatal();
        }
        Interlocked.Increment(ref sharedFaultsVerified);
        while (Interlocked.CompareExchange(ref sharedFaultsVerified, 0, 0) != processorCount)
        {
        }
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
