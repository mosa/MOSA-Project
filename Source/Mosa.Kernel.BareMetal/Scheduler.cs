// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Runtime.CompilerServices;
using System.Threading;
using Mosa.Kernel.BareMetal.IPC;
using Mosa.Runtime;

// NOTE: The scheduler called from the interrupt handler may not allocate memory!

namespace Mosa.Kernel.BareMetal;

[NoSafePoint]
public static class Scheduler
{
	#region Private Members

	private const int MaxThreads = 4096;

	private static Pointer SignalThreadTerminationMethodAddress;

	private static Thread[] Threads;

	private static int Enabled;

	private static Thread[] CurrentThreads;
	private static Thread[] RetiringThreads;
	private static int[] StartedProcessors;
	private static int[] runnableThreadCounts;
	private static int[] coreBySlot;
	private static int[] idleStates;
	private static int[] wakeupsSent;
	private static int[] wakeupsReceived;
	private static int[] wakeupsWhileBusy;
	private static int processorSlotCount;
	private static int parallelForClaim;
	private static ParallelForWork activeParallelForWork;
	private static ParallelWorkerSlot[] parallelWorkers;

	private static int clockTicks;
	private static int[] processorClockTicks;
	private static int[] processorIdleClockTicks;

	private static int NextThreadID;

	private static uint DefaultStackSize => Page.Size * 8;

	#endregion Private Members

	#region Public Members

	public static uint ClockTicks => (uint)clockTicks;

	public static uint GetProcessorClockTicks(int processor)
	{
		if (processorClockTicks == null || processor < 0 || processor >= processorSlotCount)
		{
			Debug.WriteLineM1("E", "scheduler", "processor_tick.invalid");
			Debug.Fatal();
		}
		return (uint)Interlocked.CompareExchange(ref processorClockTicks[processor], 0, 0);
	}

	/// <summary>Number of processor slots available for clock and idle tick queries.</summary>
	public static int ProcessorSlotCount => processorSlotCount;

	public static int GetWakeupsSent(int processor) => Interlocked.CompareExchange(ref wakeupsSent[processor], 0, 0);

	public static int GetWakeupsReceived(int processor) => Interlocked.CompareExchange(ref wakeupsReceived[processor], 0, 0);

	public static int GetWakeupsWhileBusy(int processor) => Interlocked.CompareExchange(ref wakeupsWhileBusy[processor], 0, 0);

	public static bool IsProcessorIdle(int processor) => IdleWakeupState.IsIdle(ref idleStates[processor]);

	/// <summary>Timer interrupts observed while the processor ran its idle thread or an explicitly marked idle wait.</summary>
	public static uint GetProcessorIdleClockTicks(int processor)
	{
		if (processorIdleClockTicks == null || processor < 0 || processor >= processorSlotCount)
		{
			Debug.WriteLineM1("E", "scheduler", "processor_idle_tick.invalid");
			Debug.Fatal();
		}
		return (uint)Interlocked.CompareExchange(ref processorIdleClockTicks[processor], 0, 0);
	}

	/// <summary>Halts the current processor and counts timer interrupts during the wait as idle.</summary>
	public static void IdleForStatistics()
	{
		var thread = GetCurrentThread();
		if (thread == null)
		{
			Platform.Scheduler.Idle();
			return;
		}
		Interlocked.Exchange(ref thread.IdleWait, 1);
		Platform.Scheduler.Idle();
		Interlocked.Exchange(ref thread.IdleWait, 0);
	}

	/// <summary>
	/// Number of scheduler slots available to inspect with <see cref="TryGetThread"/>.
	/// </summary>
	public static uint ThreadSlotCount => MaxThreads;

	public static int StartedProcessorCount
	{
		get
		{
			var count = 0;
			if (StartedProcessors == null)
				return 0;
			for (var processor = 0; processor < StartedProcessors.Length; processor++)
			{
				if (Interlocked.CompareExchange(ref StartedProcessors[processor], 0, 0) == 1)
					count++;
			}
			return count;
		}
	}

	private static bool IsCurrentProcessorStarted => Interlocked.CompareExchange(ref Enabled, 0, 0) != 0 && Interlocked.CompareExchange(ref StartedProcessors[GetProcessorIndex()], 0, 0) == 1;

	internal static bool HasCurrentThread => IsCurrentProcessorStarted && GetCurrentThread() != null;

	public static bool IsProcessorStarted(int processor) => StartedProcessors != null && processor >= 0 && processor < StartedProcessors.Length &&
		Interlocked.CompareExchange(ref StartedProcessors[processor], 0, 0) == 1;

	public static bool IsProcessorRevoked(int processor) => Interlocked.CompareExchange(ref StartedProcessors[processor], 0, 0) == -1;

	public static bool IsProcessorPending(int processor) => Interlocked.CompareExchange(ref StartedProcessors[processor], 0, 0) == 0;

	public static bool RevokeProcessorSlot(int processor)
	{
		if (processor <= 0 || processor >= processorSlotCount || Interlocked.CompareExchange(ref Enabled, 0, 0) != 0 || GetProcessorIndex() != 0)
		{
			Debug.WriteLineM1("E", "scheduler", "processor_revoke.invalid");
			Debug.Fatal();
		}
		if (!ProcessorAdmission.TryRevoke(ref StartedProcessors[processor]))
			return false;

		for (var index = processorSlotCount; index < Threads.Length; index++)
		{
			var thread = Threads[index];
			if (thread.ProcessorIndex == processor && thread.ProcessorWorker && thread.Status != ThreadStatus.Empty)
			{
				Debug.WriteLineM1("E", "scheduler", "processor_worker.revoke_invalid", "name", thread.Name, "slot", (ulong)processor);
				Debug.Fatal();
			}
		}
		SchedulerDispatch.RevokeProcessor(Threads, processorSlotCount, runnableThreadCounts, processor);
		return true;
	}

	public static bool IsManagedFaultFrame(Pointer frame, Pointer stack)
	{
		if (StartedProcessors == null || CurrentThreads == null || Interlocked.CompareExchange(ref Enabled, 0, 0) == 0)
			return false;

		var processor = GetProcessorIndex();
		if (processor < 0 || processor >= CurrentThreads.Length || Interlocked.CompareExchange(ref StartedProcessors[processor], 0, 0) != 1)
			return false;

		var thread = CurrentThreads[processor];
		if (thread == null || thread.StackBottom.IsNull || thread.StackTop <= thread.StackBottom)
			return false;

		return stack >= thread.StackBottom && stack < thread.StackTop && frame >= stack &&
			frame >= thread.StackBottom && frame < thread.StackTop && frame + 8 > frame && frame + 8 <= thread.StackTop;
	}

	public static uint CurrentMonitorOwner
	{
		get
		{
			if (StartedProcessors == null)
				return MaxThreads + 1;
			var thread = IsCurrentProcessorStarted ? GetCurrentThread() : null;
			return thread == null ? (uint)(MaxThreads + 1 + GetProcessorIndex()) : thread.Index + 1;
		}
	}

	public static void YieldForMonitor()
	{
		if (StartedProcessors != null && HasCurrentThread)
			Platform.Scheduler.Yield();
	}

	public static void RecordMonitorAcquired(uint owner) => RecordMonitorOwnership(owner, true);

	public static void RecordMonitorReleased(uint owner) => RecordMonitorOwnership(owner, false);

	private static void RecordMonitorOwnership(uint owner, bool acquired)
	{
		if (owner == 0 || owner != CurrentMonitorOwner)
		{
			Debug.WriteLineM1("E", "scheduler", "monitor_accounting.invalid");
			Debug.Fatal();
		}
		if (owner > MaxThreads)
			return;

		var thread = GetCurrentThread();
		var count = acquired ? Interlocked.Increment(ref thread.ownedMonitorCount) : Interlocked.Decrement(ref thread.ownedMonitorCount);
		if (count < 0)
		{
			Debug.WriteLineM1("E", "scheduler", "monitor_accounting.out_of_range");
			Debug.Fatal();
		}
	}

	#endregion Public Members

	#region Public API

	/// <summary>
	/// Copies active thread observations into a caller-owned buffer, beginning at the given active-thread ordinal.
	/// Returns the total observed count, which may exceed the buffer length. Entries are ordered by slot.
	/// Threads can change while scanning; this is not a stop-the-world or globally atomic snapshot.
	/// Only the first min(buffer.Length, max(0, count - startIndex)) entries are valid.
	/// </summary>
	public static int CaptureActiveThreads(ThreadSnapshot[] buffer, int startIndex = 0) => ThreadSnapshots.Capture(Threads, buffer, startIndex);

	/// <summary>
	/// Gets an existing thread slot. Its status and GC fields are transient observations, not a stop-the-world snapshot.
	/// </summary>
	public static bool TryGetThread(uint index, out Thread thread)
	{
		if (Threads == null || index >= MaxThreads)
		{
			thread = null;
			return false;
		}

		thread = Threads[index];
		return thread != null;
	}

	public static void Start()
	{
		if (!TryStart())
		{
			Debug.WriteLineM1("E", "scheduler", "processor.revoked_start");
			Debug.Fatal();
		}
	}

	public static bool TryStart()
	{
		var processor = GetProcessorIndex();

		if (processor == 0)
			Debug.WriteLineM1("D", "scheduler", "start.begin");

		var previous = ProcessorAdmission.TryStart(ref StartedProcessors[processor]);
		if (previous == -1)
			return false;
		if (previous != 0)
		{
			Debug.WriteLineM1("E", "scheduler", "processor.already_started");
			Debug.Fatal();
		}
		SetCurrentThread(null);
		if (processor == 0)
		{
			Platform.EnableManagedSecondaryProcessors();
			Interlocked.Exchange(ref Enabled, 1);
		}
		else
		{
			while (Interlocked.CompareExchange(ref Enabled, 0, 0) == 0)
			{
				Platform.Interrupt.ServicePendingShootdown();
			}
		}

		Platform.Scheduler.Start();

		Debug.WriteLineM1("D", "scheduler", "start.complete");
		return true;
	}

	/// <summary>Creates a thread on a least-loaded physical core and logical processor.</summary>
	/// <remarks>Equal loads prefer secondary slots; threads remain bound to their assigned processor and do not migrate.</remarks>
	public static uint CreateThread(ThreadStart thread)
	{
		return CreateThread(thread, DefaultStackSize, -1).Index;
	}

	/// <summary>Creates a named thread on a least-loaded physical core and logical processor.</summary>
	/// <remarks>Equal loads prefer secondary slots; threads remain bound to their assigned processor and do not migrate.</remarks>
	public static uint CreateThread(ThreadStart thread, string name)
	{
		return CreateThread(thread, DefaultStackSize, -1, false, name).Index;
	}

	/// <summary>Creates a thread with the specified initial scheduler priority.</summary>
	public static uint CreateThread(ThreadStart thread, SchedulerPriority priority) => CreateThread(thread, null, priority);

	/// <summary>Creates a named thread with the specified initial scheduler priority.</summary>
	public static uint CreateThread(ThreadStart thread, string name, SchedulerPriority priority)
	{
		Thread.GetPriorityValue(priority);
		return CreateThread(thread, DefaultStackSize, -1, false, name, priority).Index;
	}

	/// <summary>Creates a recyclable thread on a least-loaded physical core and logical processor.</summary>
	public static Thread CreateRecyclableThread(ThreadStart thread, string name, SchedulerPriority priority)
	{
		Thread.GetPriorityValue(priority);
		if (!Platform.Scheduler.SupportsMonitorOwnershipAccounting())
		{
			Debug.WriteLineM1("E", "scheduler", "recyclable_thread.invalid");
			Debug.Fatal();
		}
		return CreateThread(thread, DefaultStackSize, -1, true, name, priority);
	}

	/// <summary>
	/// Runs an index range across available processors using persistent workers and the caller.
	/// On an action exception, stops assigning work, waits for workers, and rethrows the first exception on the caller.
	/// Workers use the caller's priority for each invocation. The pool remains available for subsequent calls.
	/// Concurrent or nested calls execute serially.
	/// </summary>
	public static void ParallelFor(int startIndex, int endIndex, Action<int> action) => ParallelFor(startIndex, endIndex, action, null);

	/// <summary>Runs a parallel range and names its workers using the supplied prefix and a one-based instance number.</summary>
	/// <remarks>Worker names remain until their next assignment; null uses the default worker name.</remarks>
	public static void ParallelFor(int startIndex, int endIndex, Action<int> action, string workerName)
	{
		if (action == null)
			throw new ArgumentNullException(nameof(action));
		if (endIndex < startIndex)
			throw new ArgumentOutOfRangeException(nameof(endIndex));
		if (startIndex == endIndex)
			return;

		if (!IsCurrentProcessorStarted || processorSlotCount < 2)
		{
			for (var index = startIndex; index < endIndex; index++)
				action(index);
			return;
		}

		var workerCount = (int)Math.Min(StartedProcessorCount - 1L, (long)endIndex - startIndex - 1);
		if (workerCount == 0)
		{
			for (var index = startIndex; index < endIndex; index++)
				action(index);
			return;
		}

		if (Interlocked.CompareExchange(ref parallelForClaim, 1, 0) != 0)
		{
			for (var index = startIndex; index < endIndex; index++)
				action(index);
			return;
		}

		try
		{
			EnsureParallelWorkers();
			var work = new ParallelForWork(startIndex, endIndex, action, GetCurrentThread().Priority, workerName);
			activeParallelForWork = work;
			var caller = GetProcessorIndex();
			var assigned = 0;
			for (var processor = 0; processor < processorSlotCount && assigned < workerCount; processor++)
			{
				if (processor == caller || Interlocked.CompareExchange(ref StartedProcessors[processor], 0, 0) != 1)
					continue;
				QueueParallelWork(parallelWorkers[processor], work, assigned + 1);
				assigned++;
			}

			work.Run();
			while (work.CompletedWorkers != workerCount)
				Platform.Scheduler.Yield();
			if (work.Error != null)
				throw work.Error;
		}
		finally
		{
			activeParallelForWork = null;
			Interlocked.Exchange(ref parallelForClaim, 0);
		}
	}

	/// <summary>
	/// Creates a thread bound to a scheduler slot. A revoked, never-started slot is redirected to the BSP;
	/// otherwise the caller must ensure that the processor starts scheduling. Running threads do not migrate.
	/// </summary>
	public static uint CreateThreadOnProcessor(ThreadStart thread, int processorIndex)
	{
		return CreateThreadOnProcessor(thread, processorIndex, null);
	}

	/// <summary>Creates a named thread bound to a scheduler slot.</summary>
	public static uint CreateThreadOnProcessor(ThreadStart thread, int processorIndex, string name) =>
		CreateThreadOnProcessor(thread, processorIndex, name, SchedulerPriority.Medium);

	/// <summary>Creates a named, processor-bound thread with the specified initial priority.</summary>
	public static uint CreateThreadOnProcessor(ThreadStart thread, int processorIndex, string name, SchedulerPriority priority)
	{
		Thread.GetPriorityValue(priority);
		if (processorIndex < 0 || processorIndex >= processorSlotCount)
		{
			Debug.WriteLineM1("E", "scheduler", "thread.processor_slot_invalid");
			Debug.Fatal();
		}

		processorIndex = ResolvePinnedProcessor(processorIndex);
		return CreateThread(thread, DefaultStackSize, processorIndex, false, name, priority).Index;
	}

	/// <summary>Creates an x86 thread whose slot may be explicitly recycled after termination.</summary>
	public static Thread CreateRecyclableThreadOnProcessor(ThreadStart thread, int processorIndex)
	{
		return CreateRecyclableThreadOnProcessor(thread, processorIndex, null);
	}

	/// <summary>Creates a named x86 thread whose slot may be explicitly recycled after termination.</summary>
	public static Thread CreateRecyclableThreadOnProcessor(ThreadStart thread, int processorIndex, string name) =>
		CreateRecyclableThreadOnProcessor(thread, processorIndex, name, SchedulerPriority.Medium);

	/// <summary>Creates a recyclable, processor-bound x86 thread with the specified initial priority.</summary>
	public static Thread CreateRecyclableThreadOnProcessor(ThreadStart thread, int processorIndex, string name, SchedulerPriority priority)
	{
		Thread.GetPriorityValue(priority);
		if (!Platform.Scheduler.SupportsMonitorOwnershipAccounting() || processorIndex < 0 || processorIndex >= processorSlotCount)
		{
			Debug.WriteLineM1("E", "scheduler", "recyclable_thread.invalid");
			Debug.Fatal();
		}
		processorIndex = ResolvePinnedProcessor(processorIndex);
		return CreateThread(thread, DefaultStackSize, processorIndex, true, name, priority);
	}

	private static int ResolvePinnedProcessor(int processorIndex)
	{
		if (Interlocked.CompareExchange(ref runnableThreadCounts[processorIndex], 0, 0) >= 0)
			return processorIndex;
		Debug.WriteLineM1("W", "scheduler", "thread.processor_redirected", "slot", (ulong)processorIndex);
		return 0;
	}

	internal static Thread CreateProcessorWorkerOnProcessor(ThreadStart thread, int processorIndex, string name = null)
	{
		if (processorIndex < 0 || processorIndex >= processorSlotCount)
		{
			Debug.WriteLineM1("E", "scheduler", "processor_worker.slot_invalid");
			Debug.Fatal();
		}
		if (Interlocked.CompareExchange(ref runnableThreadCounts[processorIndex], 0, 0) < 0)
		{
			Debug.WriteLineM1("W", "scheduler", "processor_worker.slot_revoked", "slot", (ulong)processorIndex);
			return null;
		}
		return CreateThread(thread, DefaultStackSize, processorIndex, false, name, SchedulerPriority.Medium, true);
	}

	/// <summary>
	/// Recycles an opt-in slot after verified termination and release of its monitors and requests.
	/// After a successful call, no code may access the retired stack through old pointers.
	/// </summary>
	public static bool TryRecycleThread(Thread thread) => ThreadRetirement.TryRecycle(Threads, processorSlotCount, thread);

	public static void ClockInterrupt(Pointer stackSate)
	{
		if (!IsCurrentProcessorStarted)
			return;

		var processor = GetProcessorIndex();
		Interlocked.Increment(ref processorClockTicks[processor]);
		if (processor == 0)
			Interlocked.Increment(ref clockTicks);

		var thread = GetCurrentThread();
		if (SchedulerStatistics.RecordClockTick(thread, processorSlotCount))
			Interlocked.Increment(ref processorIdleClockTicks[processor]);
		ObserveRetirement(thread, stackSate);

		if (thread != null)
			SaveThreadState(thread, stackSate);

		ScheduleNextThread(thread, true);
	}

	public static void TerminateCurrentThread(Pointer stackState)
	{
		if (!IsCurrentProcessorStarted)
			return;

		var thread = GetCurrentThread();
		ObserveRetirement(thread, stackState);

		if (thread != null)
		{
			TerminateThread(thread);
		}

		ScheduleNextThread(thread);
	}

	public static void YieldCurrentThread(Pointer stackSate)
	{
		if (!IsCurrentProcessorStarted)
			return;

		var thread = GetCurrentThread();
		ObserveRetirement(thread, stackSate);

		SaveThreadState(thread, stackSate);
		ScheduleNextThread(thread);
	}

	public static void RescheduleInterrupt(Pointer stackState)
	{
		var processor = GetProcessorIndex();
		Interlocked.Increment(ref wakeupsReceived[processor]);
		if (!IdleWakeupState.Complete(ref idleStates[processor]))
		{
			Interlocked.Increment(ref wakeupsWhileBusy[processor]);
			return;
		}
		YieldCurrentThread(stackState);
	}

	public static void SystemCall(Pointer stackSate, Pointer data)
	{
		if (!IsCurrentProcessorStarted)
			return;

		var thread = GetCurrentThread();
		ObserveRetirement(thread, stackSate);
		SaveThreadState(thread, stackSate);

		var state = LockSystemCall(thread);
		var request = thread.ActiveSystemCall;
		if (request == null)
		{
			Debug.WriteLineM1("E", "scheduler", "syscall.request_missing");
			Debug.Fatal();
		}
		var completed = request.Completed;
		if (!completed)
			Sleep(thread);
		UnlockSystemCall(thread, state);

		if (!completed)
			ScheduleNextThread(thread);
	}

	/// <summary>
	/// Completes a particular request, including one whose owner has not yet gone to sleep.
	/// Returns false for a stale or already completed request.
	/// </summary>
	public static bool TryCompleteSystemCall(SystemCallRequest request, object response) => CompleteSystemCall(request, response, false);

	/// <summary>Cancels a particular outstanding request and wakes its owner.</summary>
	public static bool TryCancelSystemCall(SystemCallRequest request) => CompleteSystemCall(request, null, true);

	private static bool CompleteSystemCall(SystemCallRequest request, object response, bool cancelled)
	{
		if (request == null)
			return false;
		var thread = request.Owner;
		var state = LockSystemCall(thread);
		try
		{
			if (thread.ActiveSystemCall != request || request.Completed)
				return false;
			request.Response = response;
			request.Cancelled = cancelled;
			request.Completed = true;
			if (thread.Status == ThreadStatus.Sleeping)
				SetThreadStatus(thread, ThreadStatus.Running);
		}
		finally
		{
			UnlockSystemCall(thread, state);
		}
		request.ServiceQueue?.Complete(request);
		return true;
	}

	private static uint LockSystemCall(Thread thread)
	{
		var state = Platform.Interrupt.SaveAndDisable();
		while (Interlocked.CompareExchange(ref thread.SystemCallCompletionClaim, 1, 0) != 0)
			Platform.Interrupt.ServicePendingShootdown();
		return state;
	}

	private static void UnlockSystemCall(Thread thread, uint state)
	{
		Interlocked.Exchange(ref thread.SystemCallCompletionClaim, 0);
		Platform.Interrupt.Restore(state);
	}

	#endregion Public API

	#region Internal API

	/// <summary>Initializes scheduler state once during kernel startup or an isolated scheduler probe.</summary>
	public static void Setup()
	{
		Debug.WriteLineM1("D", "scheduler", "setup.begin");

		Enabled = 0;
		processorSlotCount = Platform.Scheduler.GetProcessorSlotCount();
		if (processorSlotCount < 1 || processorSlotCount > 256)
		{
			Debug.WriteLineM1("E", "scheduler", "processor_slot_count.invalid");
			Debug.Fatal();
		}
		Threads = new Thread[MaxThreads];
		CurrentThreads = new Thread[processorSlotCount];
		RetiringThreads = new Thread[processorSlotCount];
		StartedProcessors = new int[processorSlotCount];
		runnableThreadCounts = new int[processorSlotCount];
		ProcessorTopologyInfo[] topology = null;
		if (ProcessorInformation.TopologySlotCount == processorSlotCount)
		{
			topology = new ProcessorTopologyInfo[processorSlotCount];
			for (var slot = 0; slot < processorSlotCount; slot++)
				topology[slot] = ProcessorInformation.GetTopology(slot);
		}

		coreBySlot = SchedulerDispatch.BuildCoreMap(topology, processorSlotCount);
		idleStates = new int[processorSlotCount];
		wakeupsSent = new int[processorSlotCount];
		wakeupsReceived = new int[processorSlotCount];
		wakeupsWhileBusy = new int[processorSlotCount];
		processorClockTicks = new int[processorSlotCount];
		processorIdleClockTicks = new int[processorSlotCount];
		clockTicks = 0;
		NextThreadID = 0;

		for (var i = 0u; i < MaxThreads; i++)
		{
			Threads[i] = new Thread(i);
		}

		SignalThreadTerminationMethodAddress = GetAddress(SignalTermination);

		var address = GetAddress(IdleThread);

		for (var processor = 0; processor < processorSlotCount; processor++)
		{
			Threads[processor].CreationClaim = 1;
			CreateThread(address, 2, (uint)processor, processor);
			Threads[processor].Name = "Idle";
		}

		Debug.WriteLineM1("I", "scheduler", "setup.complete");
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	internal static void SignalTermination()
	{
		Platform.Scheduler.SignalTermination();
	}

	/// <summary>Creates a request before it is published to a service.</summary>
	public static SystemCallRequest BeginSystemCall()
	{
		var thread = GetCurrentThread();
		if (thread == null || !IsCurrentProcessorStarted)
		{
			Debug.WriteLineM1("E", "scheduler", "syscall.thread_missing");
			Debug.Fatal();
		}
		var request = new SystemCallRequest(thread);
		var state = LockSystemCall(thread);
		if (thread.ActiveSystemCall != null)
		{
			Debug.WriteLineM1("E", "scheduler", "syscall.nested");
			Debug.Fatal();
		}
		thread.ActiveSystemCall = request;
		UnlockSystemCall(thread, state);
		return request;
	}

	/// <summary>Waits for the current thread's request and consumes its response; cancellation returns null.</summary>
	public static object WaitSystemCall(SystemCallRequest request)
	{
		TryWaitSystemCall(request, out var response);
		return response;
	}

	/// <summary>Waits for and consumes a request; returns false if it was cancelled.</summary>
	public static bool TryWaitSystemCall(SystemCallRequest request, out object response)
	{
		var thread = GetCurrentThread();
		if (request == null || thread == null || request.Owner != thread || thread.ActiveSystemCall != request)
		{
			Debug.WriteLineM1("E", "scheduler", "syscall.request_invalid");
			Debug.Fatal();
		}
		Platform.Scheduler.SignalSystemCall();
		var state = LockSystemCall(thread);
		if (!request.Completed)
		{
			Debug.WriteLineM1("E", "scheduler", "syscall.resumed_early");
			Debug.Fatal();
		}
		response = request.Response;
		var succeeded = !request.Cancelled;
		request.Response = null;
		thread.ActiveSystemCall = null;
		UnlockSystemCall(thread, state);
		return succeeded;
	}

	internal static void SendMessage(MessageQueue messageQueue, object data, bool async)
	{
		var thread = GetCurrentThread();

		var message = async ? new Message(data, thread) : new Message(data);

		if (!messageQueue.TryAdd(message))
		{
			Debug.WriteLineM1("E", "scheduler", "service.closed");
			Debug.Fatal();
		}
	}

	internal static Thread GetCurrentThread()
	{
		return CurrentThreads == null ? null : CurrentThreads[GetProcessorIndex()];
	}

	public static Thread GetFailureThread()
	{
		var processor = Platform.Scheduler.GetProcessorIndex();

		return CurrentThreads != null && processor >= 0 && processor < CurrentThreads.Length ? CurrentThreads[processor] : null;
	}

	private static int GetProcessorIndex()
	{
		var processor = Platform.Scheduler.GetProcessorIndex();
		if (processor < 0 || processor >= processorSlotCount)
		{
			Debug.WriteLineM1("E", "scheduler", "processor.unknown");
			Debug.Fatal();
		}
		return processor;
	}

	private static int ReserveLeastLoadedProcessor()
	{
		var interruptState = Platform.Interrupt.SaveAndDisable();
		try
		{
			return SchedulerDispatch.SelectLeastLoadedAndReserve(runnableThreadCounts, coreBySlot);
		}
		finally
		{
			Platform.Interrupt.Restore(interruptState);
		}
	}

	internal static void SleepCurrentThread()
	{
		var thread = GetCurrentThread();
		if (thread == null || !IsCurrentProcessorStarted)
		{
			Debug.WriteLineM1("E", "scheduler", "thread.sleep_outside_scheduler");
			Debug.Fatal();
		}

		SetThreadStatus(thread, ThreadStatus.Sleeping);
	}

	[Mosa.Runtime.NoSafePoint]
	internal static void WakeThread(uint threadIndex)
	{
		if (Threads == null || threadIndex >= Threads.Length)
		{
			Debug.WriteLineM1("E", "scheduler", "thread.wake_invalid");
			Debug.Fatal();
		}

		var thread = Threads[threadIndex];
		if (thread.Status == ThreadStatus.Sleeping)
			SetThreadStatus(thread, ThreadStatus.Running);
	}

	[Mosa.Runtime.NoSafePoint]
	private static void SetThreadStatus(Thread thread, ThreadStatus status)
	{
		var interruptState = Platform.Interrupt.SaveAndDisable();
		try
		{
			SchedulerDispatch.SetRunnableStatus(thread, runnableThreadCounts, status, thread.Index >= processorSlotCount);
			if (status == ThreadStatus.Running && thread.Index >= processorSlotCount)
				WakeIdleProcessor(thread.ProcessorIndex);
		}
		finally
		{
			Platform.Interrupt.Restore(interruptState);
		}
	}

	private static void WakeIdleProcessor(int processor)
	{
		if (processor < 0 || processor >= processorSlotCount || Interlocked.CompareExchange(ref StartedProcessors[processor], 0, 0) != 1 ||
			!IdleWakeupState.TryClaim(ref idleStates[processor]))
			return;

		Interlocked.Increment(ref wakeupsSent[processor]);
		if (!Platform.Scheduler.WakeProcessor(processor))
		{
			Debug.WriteLineM1("E", "scheduler", "reschedule.ipi_failed");
			Debug.Fatal();
		}
	}

	#endregion Internal API

	#region Private API

	private static Thread CreateThread(ThreadStart thread, uint stackSize, int processorIndex, bool recyclable = false, string name = null, SchedulerPriority priority = SchedulerPriority.Medium, bool processorWorker = false)
	{
		Debug.WriteLineM1("T", "scheduler", "thread.create.begin");

		var address = GetAddress(thread);
		var target = GetTarget(thread);

		var newthread = CreateThread(address, target, stackSize, processorIndex, recyclable, name, priority, processorWorker);
		newthread.Start = thread;

		Debug.WriteLineM1("T", "scheduler", "thread.create.complete");

		return newthread;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IdleThread()
	{
		while (true)
		{
			if (!Platform.Scheduler.SupportsIdleWakeup())
			{
				Platform.Scheduler.Idle();
				continue;
			}

			var interruptState = Platform.Interrupt.SaveAndDisable();
			if ((interruptState & 0x200) == 0)
			{
				Debug.WriteLineM1("E", "scheduler", "idle.interrupts_disabled");
				Debug.Fatal();
			}

			var processor = GetProcessorIndex();
			IdleWakeupState.Publish(ref idleStates[processor]);
			if (Interlocked.CompareExchange(ref runnableThreadCounts[processor], 0, 0) != 0 &&
				IdleWakeupState.TryLeave(ref idleStates[processor]))
			{
				Platform.Interrupt.Restore(interruptState);
				Platform.Scheduler.Yield();
				continue;
			}

			Platform.Scheduler.EnableInterruptsAndHalt();
		}
	}

	private static void ScheduleNextThread(Thread currentThread, bool timerTick = false)
	{
		if (currentThread != null && currentThread.Index == GetProcessorIndex() &&
			!IdleWakeupState.TryLeave(ref idleStates[currentThread.Index]))
			return;

		var thread = GetNextThread(currentThread, timerTick);
		if (currentThread != null && currentThread.Status == ThreadStatus.Terminating)
		{
			var processor = GetProcessorIndex();
			if (RetiringThreads[processor] != null || thread == currentThread)
			{
				Debug.WriteLineM1("E", "scheduler", "thread.retirement_invalid");
				Debug.Fatal();
			}
			RetiringThreads[processor] = currentThread;
		}
		SwitchToThread(thread);
	}

	private static void ObserveRetirement(Thread current, Pointer interruptFrame)
	{
		var processor = GetProcessorIndex();
		var retiring = RetiringThreads[processor];
		if (retiring == null)
			return;
		if (!ThreadRetirement.TryMarkTerminated(retiring, current, interruptFrame))
		{
			Debug.WriteLineM1("E", "scheduler", "thread.retired_stack_unverified");
			Debug.Fatal();
		}
		RetiringThreads[processor] = null;
	}

	private static void TerminateThread(Thread thread)
	{
		if (thread.Status == ThreadStatus.Running || thread.Status == ThreadStatus.Sleeping)
		{
			SetThreadStatus(thread, ThreadStatus.Terminating);

			// TODO: release stack memory
		}
	}

	private static Thread GetNextThread(Thread currentThread, bool timerTick)
	{
		var processor = GetProcessorIndex();
		return SchedulerDispatch.Select(Threads, currentThread, processorSlotCount, processor, Threads[processor], timerTick);
	}

	private static Pointer GetAddress(ThreadStart d) => Intrinsic.GetDelegateMethodAddress(d);

	private static Pointer GetTarget(ThreadStart d) => Intrinsic.GetDelegateTargetAddress(d);

	private static Pointer GetAddress(ParameterizedThreadStart d)
	{
		return Intrinsic.GetDelegateTargetAddress(d);
	}

	private static Thread CreateThread(Pointer methodAddress, uint stackSize, int processorIndex, bool recyclable, string name, SchedulerPriority priority, bool processorWorker) =>
		CreateThread(methodAddress, Pointer.Zero, stackSize, processorIndex, recyclable, name, priority, processorWorker);

	private static Thread CreateThread(Pointer methodAddress, Pointer target, uint stackSize, int processorIndex, bool recyclable, string name, SchedulerPriority priority, bool processorWorker)
	{
		Debug.WriteLineM1("T", "scheduler", "thread.create_with_stack.begin");

		var index = FindEmptyThreadSlot(recyclable);

		if (index == 0 || stackSize == 0 || stackSize > uint.MaxValue - (Page.Size - 1))
		{
			Debug.WriteLineM1("E", "scheduler", "thread.slot_or_stack_invalid");
			Debug.Fatal();
		}

		var pages = (stackSize + Page.Size - 1) / Page.Size;
		var thread = CreateThread(methodAddress, target, pages, index, processorIndex, name, priority, processorWorker);

		Debug.WriteLineM1("T", "scheduler", "thread.create_with_stack.complete");

		return thread;
	}

	private static Thread CreateThread(Pointer methodAddress, uint pages, uint threadID, int processorIndex, string name = null, SchedulerPriority priority = SchedulerPriority.Medium, bool processorWorker = false) =>
		CreateThread(methodAddress, Pointer.Zero, pages, threadID, processorIndex, name, priority, processorWorker);

	private static Thread CreateThread(Pointer methodAddress, Pointer target, uint pages, uint threadID, int processorIndex, string name = null, SchedulerPriority priority = SchedulerPriority.Medium, bool processorWorker = false)
	{
		Debug.WriteLineM1("T", "scheduler", "thread.create_on_processor.begin");

		var thread = Threads[threadID];

		var stack = thread.RecycledStackBottom;
		var stackTop = thread.RecycledStackTop;
		if (stack.IsNull)
		{
			stack = VirtualPageAllocator.ReservePages(pages);
			stackTop = stack + (pages * Page.Size);
			var architecture = Platform.GetPlatformArchitecture();
			if (architecture == Mosa.DeviceSystem.Misc.PlatformArchitecture.X86 || architecture == Mosa.DeviceSystem.Misc.PlatformArchitecture.X64)
				VirtualPageAllocator.AllocatePages(stack, pages);
		}
		else
		{
			if (stackTop <= stack || stackTop.ToUInt64() - stack.ToUInt64() != pages * Page.Size)
			{
				Debug.WriteLineM1("E", "scheduler", "thread.recycled_stack_invalid");
				Debug.Fatal();
			}
			for (var page = 0u; page < pages; page++)
				Page.ClearPage(stack + page * Page.Size);
			thread.RecycledStackBottom = Pointer.Zero;
			thread.RecycledStackTop = Pointer.Zero;
		}
		if (stack.IsNull || stackTop <= stack)
		{
			Debug.WriteLineM1("E", "scheduler", "thread.stack_allocation_failed");
			Debug.Fatal();
		}

		var bottom = Platform.Scheduler.SetupThreadStack(stackTop, methodAddress, SignalThreadTerminationMethodAddress);

		thread.StackBottom = stack;
		thread.StackTop = stackTop;
		thread.StackStatePointer = bottom;
		Platform.Scheduler.SetupThreadTarget(stackTop, target);
		thread.Ticks = 0;
		thread.RunTicks = 0;
		thread.ID = (uint)Interlocked.Increment(ref NextThreadID);
		thread.Name = name;
		thread.Priority = priority;
		thread.RemainingQuantum = 0;
		thread.ProcessorPinned = threadID >= processorSlotCount && processorIndex >= 0;
		thread.ProcessorWorker = processorWorker;
		if (threadID >= processorSlotCount && processorIndex < 0)
		{
			processorIndex = ReserveLeastLoadedProcessor();
			thread.ProcessorIndex = processorIndex;
			thread.Status = ThreadStatus.Running;
			var interruptState = Platform.Interrupt.SaveAndDisable();
			WakeIdleProcessor(processorIndex);
			Platform.Interrupt.Restore(interruptState);
		}
		else
		{
			thread.ProcessorIndex = processorIndex;
			if (threadID >= processorSlotCount)
				SetThreadStatus(thread, ThreadStatus.Running);
			else
				thread.Status = ThreadStatus.Running;
		}

		Debug.WriteLineM1("T", "scheduler", "thread.create_on_processor.complete");

		return thread;
	}

	private static void SaveThreadState(Thread thread, Pointer stackSate)
	{
		thread.StackStatePointer = stackSate;
	}

	private static void Sleep(Thread thread)
	{
		SetThreadStatus(thread, ThreadStatus.Sleeping);
	}

	private static void SetCurrentThread(Thread thread)
	{
		CurrentThreads[GetProcessorIndex()] = thread;
	}

	private static void SwitchToThread(Thread thread)
	{
		SchedulerStatistics.RecordDispatch(thread, processorSlotCount);

		SetCurrentThread(thread);

		Platform.Scheduler.SwitchToThread(thread);
	}

	private sealed class ParallelWorkerSlot
	{
		internal Thread Thread;
		internal ParallelForWork Pending;
	}

	private static void EnsureParallelWorkers()
	{
		if (parallelWorkers != null)
			return;
		var workers = new ParallelWorkerSlot[processorSlotCount];
		for (var processor = 0; processor < workers.Length; processor++)
			workers[processor] = new ParallelWorkerSlot();
		parallelWorkers = workers;
		for (var processor = 0; processor < workers.Length; processor++)
		{
			if (Interlocked.CompareExchange(ref StartedProcessors[processor], 0, 0) == 1)
				workers[processor].Thread = CreateProcessorWorkerOnProcessor(ParallelWorker, processor, "Parallel worker");
		}
	}

	private static void QueueParallelWork(ParallelWorkerSlot worker, ParallelForWork work, int instance)
	{
		var thread = worker.Thread;
		var name = work.GetWorkerName(instance);
		var state = LockSystemCall(thread);
		thread.Name = name;
		thread.Priority = work.Priority;
		worker.Pending = work;
		var request = thread.ActiveSystemCall;
		if (request != null && !request.Completed)
		{
			request.Completed = true;
			if (thread.Status == ThreadStatus.Sleeping)
				SetThreadStatus(thread, ThreadStatus.Running);
		}
		UnlockSystemCall(thread, state);
	}

	private static void ParallelWorker()
	{
		var worker = parallelWorkers[GetProcessorIndex()];
		var thread = GetCurrentThread();
		var request = new SystemCallRequest(thread);
		while (true)
		{
			var state = LockSystemCall(thread);
			var work = worker.Pending;
			worker.Pending = null;
			if (work == null)
			{
				request.Completed = false;
				thread.ActiveSystemCall = request;
			}
			UnlockSystemCall(thread, state);
			if (work != null)
			{
				work.RunWorker();
				continue;
			}

			Platform.Scheduler.SignalSystemCall();
			state = LockSystemCall(thread);
			thread.ActiveSystemCall = null;
			UnlockSystemCall(thread, state);
		}
	}

	private static uint FindEmptyThreadSlot(bool recyclable)
	{
		Debug.WriteLineM1("T", "scheduler", "thread.find_empty_slot.begin");

		var kind = recyclable ? Thread.RecyclableSlot : Thread.LegacySlot;
		for (var i = (uint)processorSlotCount; i < MaxThreads; i++)
		{
			var candidate = Threads[i];
			if (candidate.Status != ThreadStatus.Empty || (candidate.SlotKind != 0 && candidate.SlotKind != kind) ||
				Interlocked.CompareExchange(ref candidate.CreationClaim, 1, 0) != 0)
				continue;
			candidate.SlotKind = kind;
			return i;
		}

		Debug.WriteLineM1("T", "scheduler", "thread.find_empty_slot.complete");

		return 0;
	}

	#endregion Private API
}
