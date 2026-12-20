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
	private static int processorSlotCount;

	private static int clockTicks;
	private static int[] processorClockTicks;

	private static int NextThreadID;

	private static uint DefaultStackSize => Page.Size * 8;

	#endregion Private Members

	#region Public Members

	public static uint ClockTicks => (uint)clockTicks;

	public static uint GetProcessorClockTicks(int processor)
	{
		if (processorClockTicks == null || processor < 0 || processor >= processorSlotCount)
		{
			Debug.WriteLine("Scheduler: invalid processor tick query");
			Debug.Fatal();
		}
		return (uint)Interlocked.CompareExchange(ref processorClockTicks[processor], 0, 0);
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
				if (Interlocked.CompareExchange(ref StartedProcessors[processor], 0, 0) != 0)
					count++;
			}
			return count;
		}
	}

	private static bool IsCurrentProcessorStarted => Interlocked.CompareExchange(ref Enabled, 0, 0) != 0 && Interlocked.CompareExchange(ref StartedProcessors[GetProcessorIndex()], 0, 0) != 0;

	internal static bool HasCurrentThread => IsCurrentProcessorStarted && GetCurrentThread() != null;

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

	#endregion Public Members

	#region Public API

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
		Debug.WriteLine("Scheduler:Start()");

		var processor = GetProcessorIndex();
		if (Interlocked.CompareExchange(ref StartedProcessors[processor], 1, 0) != 0)
		{
			Debug.WriteLine("Scheduler: processor already started");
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

		Debug.WriteLine("Scheduler:Start() [Exit]");
	}

	public static uint CreateThread(ThreadStart thread)
	{
		return CreateThread(thread, DefaultStackSize, -1).Index;
	}

	/// <summary>
	/// Creates a thread bound to a scheduler slot. The caller must ensure that the processor starts scheduling;
	/// otherwise the thread will not run. Threads cannot migrate after placement.
	/// </summary>
	public static uint CreateThreadOnProcessor(ThreadStart thread, int processorIndex)
	{
		if (processorIndex < 0 || processorIndex >= processorSlotCount)
		{
			Debug.WriteLine("Scheduler: invalid thread processor slot");
			Debug.Fatal();
		}

		return CreateThread(thread, DefaultStackSize, processorIndex).Index;
	}

	public static void ClockInterrupt(Pointer stackSate)
	{
		if (!IsCurrentProcessorStarted)
			return;

		var processor = GetProcessorIndex();
		Interlocked.Increment(ref processorClockTicks[processor]);
		if (processor == 0)
			Interlocked.Increment(ref clockTicks);

		var thread = GetCurrentThread();
		ObserveRetirement(thread, stackSate);

		if (thread != null)
			SaveThreadState(thread, stackSate);

		ScheduleNextThread(thread);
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
			Debug.WriteLine("Scheduler: system call without a request");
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
	/// Completes a sleeping thread's current system call. The caller must match the response to the correct request;
	/// thread slots alone do not distinguish successive calls.
	/// </summary>
	public static void SetSystemCallReturn(uint threadID, object response)
	{
		if (Threads == null || threadID >= MaxThreads)
		{
			Debug.WriteLine("Scheduler: invalid system call thread slot");
			Debug.Fatal();
		}

		var thread = Threads[threadID];
		var state = LockSystemCall(thread);
		try
		{
			var request = thread.ActiveSystemCall;
			if (request == null || !request.Legacy || request.Completed || thread.Status != ThreadStatus.Sleeping)
			{
				Debug.WriteLine("WARNING: no sleeping legacy system call");
				return;
			}
			request.Response = response;
			request.Completed = true;
			thread.Status = ThreadStatus.Running;
		}
		finally
		{
			UnlockSystemCall(thread, state);
		}
	}

	/// <summary>
	/// Completes a particular request, including one whose owner has not yet gone to sleep.
	/// Returns false for a stale or already completed request.
	/// </summary>
	public static bool TryCompleteSystemCall(SystemCallRequest request, object response)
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
			request.Completed = true;
			if (thread.Status == ThreadStatus.Sleeping)
				thread.Status = ThreadStatus.Running;
			return true;
		}
		finally
		{
			UnlockSystemCall(thread, state);
		}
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

	internal static void Setup()
	{
		Debug.WriteLine("Scheduler:Setup()");

		Enabled = 0;
		processorSlotCount = Platform.Scheduler.GetProcessorSlotCount();
		if (processorSlotCount < 1 || processorSlotCount > 256)
		{
			Debug.WriteLine("Scheduler: invalid processor slot count");
			Debug.Fatal();
		}
		Threads = new Thread[MaxThreads];
		CurrentThreads = new Thread[processorSlotCount];
		RetiringThreads = new Thread[processorSlotCount];
		StartedProcessors = new int[processorSlotCount];
		processorClockTicks = new int[processorSlotCount];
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
		}

		Debug.WriteLine("Scheduler:Setup() [Exit]");
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	internal static void SignalTermination()
	{
		Platform.Scheduler.SignalTermination();
	}

	/// <summary>
	/// Suspends the current thread until its system call is completed and returns the supplied response.
	/// </summary>
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static object SignalSystemCall() => WaitSystemCall(BeginSystemCall(true));

	/// <summary>Creates a request before it is published to a service.</summary>
	public static SystemCallRequest BeginSystemCall() => BeginSystemCall(false);

	private static SystemCallRequest BeginSystemCall(bool legacy)
	{
		var thread = GetCurrentThread();
		if (thread == null || !IsCurrentProcessorStarted)
		{
			Debug.WriteLine("Scheduler: system call without a running thread");
			Debug.Fatal();
		}
		var request = new SystemCallRequest(thread, legacy);
		var state = LockSystemCall(thread);
		if (thread.ActiveSystemCall != null)
		{
			Debug.WriteLine("Scheduler: nested system call");
			Debug.Fatal();
		}
		thread.ActiveSystemCall = request;
		UnlockSystemCall(thread, state);
		return request;
	}

	/// <summary>Waits for the current thread's request and consumes its response.</summary>
	public static object WaitSystemCall(SystemCallRequest request)
	{
		var thread = GetCurrentThread();
		if (request == null || thread == null || request.Owner != thread || thread.ActiveSystemCall != request)
		{
			Debug.WriteLine("Scheduler: invalid system call request");
			Debug.Fatal();
		}
		Platform.Scheduler.SignalSystemCall();
		var state = LockSystemCall(thread);
		if (!request.Completed)
		{
			Debug.WriteLine("Scheduler: resumed before system call completed");
			Debug.Fatal();
		}
		var response = request.Response;
		request.Response = null;
		thread.ActiveSystemCall = null;
		UnlockSystemCall(thread, state);
		return response;
	}

	internal static void SendMessage(MessageQueue messageQueue, object data, bool async)
	{
		var thread = GetCurrentThread();

		var message = async ? new Message(data, thread) : new Message(data);

		messageQueue.Add(message);
	}

	internal static Thread GetCurrentThread()
	{
		return CurrentThreads == null ? null : CurrentThreads[GetProcessorIndex()];
	}

	private static int GetProcessorIndex()
	{
		var processor = Platform.Scheduler.GetProcessorIndex();
		if (processor < 0 || processor >= processorSlotCount)
		{
			Debug.WriteLine("Scheduler: unknown processor");
			Debug.Fatal();
		}
		return processor;
	}

	#endregion Internal API

	#region Private API

	private static Thread CreateThread(ThreadStart thread, uint stackSize, int processorIndex)
	{
		Debug.WriteLine("Scheduler:CreateThread()");

		var address = GetAddress(thread);

		var newthread = CreateThread(address, stackSize, processorIndex);

		Debug.WriteLine("Scheduler:CreateThread() [Exit]");

		return newthread;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void IdleThread()
	{
		while (true)
		{
			Platform.Scheduler.Idle();
		}
	}

	private static void ScheduleNextThread(Thread currentThread)
	{
		var thread = GetNextThread(currentThread);
		if (currentThread != null && currentThread.Status == ThreadStatus.Terminating)
		{
			var processor = GetProcessorIndex();
			if (RetiringThreads[processor] != null || thread == currentThread)
			{
				Debug.WriteLine("Scheduler: invalid retirement transition");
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
			Debug.WriteLine("Scheduler: cannot verify retired stack switch");
			Debug.Fatal();
		}
		RetiringThreads[processor] = null;
	}

	private static void TerminateThread(Thread thread)
	{
		if (thread.Status == ThreadStatus.Running || thread.Status == ThreadStatus.Sleeping)
		{
			thread.Status = ThreadStatus.Terminating;

			// TODO: release stack memory
		}
	}

	private static Thread GetNextThread(Thread currentThread)
	{
		var processor = GetProcessorIndex();
		return SchedulerDispatch.Select(Threads, currentThread, processorSlotCount, processor, Threads[processor]);
	}

	private static Pointer GetAddress(ThreadStart d)
	{
		return Intrinsic.GetDelegateMethodAddress(d);
	}

	private static Pointer GetAddress(ParameterizedThreadStart d)
	{
		return Intrinsic.GetDelegateTargetAddress(d);
	}

	private static Thread CreateThread(Pointer methodAddress, uint stackSize, int processorIndex)
	{
		Debug.WriteLine("Scheduler:CreateThread(Pointer,uint)");

		var index = FindEmptyThreadSlot();

		if (index == 0 || stackSize == 0 || stackSize > uint.MaxValue - (Page.Size - 1))
		{
			Debug.WriteLine("Scheduler: thread slots exhausted or invalid stack size");
			Debug.Fatal();
		}

		var pages = (stackSize + Page.Size - 1) / Page.Size;
		var thread = CreateThread(methodAddress, pages, index, processorIndex);

		Debug.WriteLine("Scheduler:CreateThread(Pointer,uint) [Exit]");

		return thread;
	}

	private static Thread CreateThread(Pointer methodAddress, uint pages, uint threadID, int processorIndex)
	{
		Debug.WriteLine("Scheduler:CreateThread(Pointer, uint, uint)");

		var thread = Threads[threadID];

		var stack = VirtualPageAllocator.ReservePages(pages);
		var stackTop = stack + (pages * Page.Size);
		if (stack.IsNull || stackTop <= stack)
		{
			Debug.WriteLine("Scheduler: stack allocation failed");
			Debug.Fatal();
		}

		var bottom = Platform.Scheduler.SetupThreadStack(stackTop, methodAddress, SignalThreadTerminationMethodAddress);

		thread.StackBottom = stack;
		thread.StackTop = stackTop;
		thread.StackStatePointer = bottom;
		thread.Ticks = 0;
		thread.ID = (uint)Interlocked.Increment(ref NextThreadID);
		thread.ProcessorIndex = processorIndex;
		thread.Status = ThreadStatus.Running;

		Debug.WriteLine("Scheduler:CreateThread(Pointer, uint, uint) [Exit]");

		return thread;
	}

	private static void SaveThreadState(Thread thread, Pointer stackSate)
	{
		thread.StackStatePointer = stackSate;
	}

	private static void Sleep(Thread thread)
	{
		thread.Status = ThreadStatus.Sleeping;
	}

	private static void SetCurrentThread(Thread thread)
	{
		CurrentThreads[GetProcessorIndex()] = thread;
	}

	private static void SwitchToThread(Thread thread)
	{
		thread.Ticks++;

		SetCurrentThread(thread);

		Platform.Scheduler.SwitchToThread(thread);
	}

	private static uint FindEmptyThreadSlot()
	{
		Debug.WriteLine("Scheduler:FindEmptyThreadSlot()");

		for (var i = (uint)processorSlotCount; i < MaxThreads; i++)
		{
			if (Threads[i].Status == ThreadStatus.Empty && Interlocked.CompareExchange(ref Threads[i].CreationClaim, 1, 0) == 0)
				return i;
		}

		Debug.WriteLine("Scheduler:FindEmptyThreadSlot() [Exit]");

		return 0;
	}

	#endregion Private API
}
