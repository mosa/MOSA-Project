// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Misc;
using Mosa.Kernel.BareMetal.BootMemory;
using Mosa.Runtime;
using Mosa.Runtime.Plug;
using Mosa.Runtime.RISCV64;

namespace Mosa.Kernel.BareMetal.RISCV64;

/// <summary>
/// Single-hart identity-mapped platform. Timer, PLIC, and scheduler traps save
/// complete integer/scalar-FP frames; SMP startup remains unsupported.
/// </summary>
public static class PlatformPlug
{
	private const ulong RamAddress = InitialLayout.RamAddress;
	private const ulong RamEnd = InitialLayout.RamEnd;
	private const ulong BootReservedAddress = InitialLayout.BootReservedAddress;
	private const ulong BootReservedSize = InitialLayout.BootReservedSize;
	private const ulong InitialGCAddress = InitialLayout.KernelReservedEnd;
	private const ulong InitialGCSize = InitialLayout.InitialGCSize;
	private const ulong KernelReservedAddress = RamAddress;
	private const ulong KernelReservedSize = InitialGCAddress - RamAddress;
	private const ulong AvailableAddress = InitialGCAddress + InitialGCSize;
	private const ulong AvailableSize = BootReservedAddress - AvailableAddress;
	private const uint MemoryMapEntryCount = 2;
	private static SerialConsoleInput consoleInput;

	public static void ForceInclude()
	{ }

	[Plug("Mosa.Kernel.BareMetal.Platform::Setup")]
	public static void Setup(Pointer stackFrame) => SerialController.Setup();

	[Plug("Mosa.Kernel.BareMetal.Platform::Initialize")]
	public static void Initialize()
	{
		consoleInput = new SerialConsoleInput();
		ScreenConsole.SetInput(consoleInput);
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::GetAvailableMemoryRange")]
	public static AddressRange GetAvailableMemoryRange() => new(AvailableAddress, AvailableSize);

	[Plug("Mosa.Kernel.BareMetal.Platform::GetImportMemoryMapEntryCount")]
	public static uint GetImportMemoryMapEntryCount() => MemoryMapEntryCount;

	[Plug("Mosa.Kernel.BareMetal.Platform::ImportMemoryMap")]
	public static void ImportMemoryMap()
	{
		BootMemoryMap.SetMemoryMap(new Pointer(KernelReservedAddress), KernelReservedSize, BootMemoryType.Kernel);
		BootMemoryMap.SetMemoryMap(new Pointer(AvailableAddress), AvailableSize, BootMemoryType.Available);
		BootMemoryMap.SetPhysicalMemoryEnd(new Pointer(RamEnd));
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::GetBootReservedRegion")]
	public static AddressRange GetBootReservedRegion() => new(BootReservedAddress, BootReservedSize);

	[Plug("Mosa.Kernel.BareMetal.Platform::GetInitialGCMemoryPool")]
	public static AddressRange GetInitialGCMemoryPool() => new(InitialGCAddress, InitialGCSize);

	[Plug("Mosa.Kernel.BareMetal.Platform::GetPlatformArchitecture")]
	public static PlatformArchitecture GetPlatformArchitecture() => PlatformArchitecture.RISCV64;

	[Plug("Mosa.Kernel.BareMetal.Platform::GetProcessorCount")]
	public static int GetProcessorCount() => 1;

	[Plug("Mosa.Kernel.BareMetal.Platform::StartSecondaryProcessors")]
	public static void StartSecondaryProcessors()
	{ }

	[Plug("Mosa.Kernel.BareMetal.Platform::ConsoleWrite")]
	public static void ConsoleWrite(byte value) => SerialController.Write(value);

	[Plug("Mosa.Kernel.BareMetal.Platform::IsDebugOutputAvailable")]
	public static bool IsDebugOutputAvailable() => true;

	[Plug("Mosa.Kernel.BareMetal.Platform::DebugWrite")]
	public static void DebugWrite(byte value) => SerialController.Write(value);

	[Plug("System.Threading.Thread::Yield")]
	public static bool ThreadYield()
	{
		BareMetal.Scheduler.YieldForMonitor();
		return true;
	}

	[NoSafePoint]
	[Plug("Mosa.Runtime.MonitorSupport::GetCurrentOwner")]
	public static uint GetMonitorOwner() => BareMetal.Scheduler.CurrentMonitorOwner;

	[NoSafePoint]
	[Plug("Mosa.Runtime.MonitorSupport::OnAcquired")]
	public static void MonitorAcquired(uint owner) => BareMetal.Scheduler.RecordMonitorAcquired(owner);

	[NoSafePoint]
	[Plug("Mosa.Runtime.MonitorSupport::OnReleased")]
	public static void MonitorReleased(uint owner) => BareMetal.Scheduler.RecordMonitorReleased(owner);

	[NoSafePoint]
	[Plug("Mosa.Runtime.MonitorSupport::OnContention")]
	public static void YieldForMonitor() => BareMetal.Scheduler.YieldForMonitor();

	public static class InterruptPlug
	{
		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::Initialize")]
		public static void Initialize() => InterruptController.Initialize();

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::SetHandler")]
		public static void SetHandler(InterruptHandler interruptHandler) => InterruptController.SetHandler(interruptHandler);

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::InitializeRouting")]
		public static void InitializeRouting() => InterruptController.InitializeRouting();

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::SupportsDeferredDispatch")]
		public static bool SupportsDeferredDispatch() => false;

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::GetDeviceIRQ")]
		public static int GetDeviceIRQ(uint interrupt) => InterruptController.GetDeviceIRQ(interrupt);

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::ResolveDeviceIRQ")]
		public static int ResolveDeviceIRQ(uint interrupt, bool isa) => InterruptController.ResolveDeviceIRQ(interrupt, isa);

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::ConfigureDeviceIRQ")]
		public static bool ConfigureDeviceIRQ(byte route, bool activeLow, bool levelTriggered, bool firstHandler)
			=> InterruptController.ConfigureDeviceIRQ(route, activeLow, levelTriggered, firstHandler);

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::Enable")]
		public static void Enable() => InterruptController.Enable();

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::Disable")]
		public static void Disable() => InterruptController.Disable();

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::EnableIRQ")]
		public static void EnableIRQ(byte irq) => InterruptController.EnableIRQ(irq);

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::DisableIRQ")]
		public static void DisableIRQ(byte irq) => InterruptController.DisableIRQ(irq);

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::SaveAndDisable")]
		public static uint SaveAndDisable() => InterruptController.SaveAndDisableInterrupts();

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::Restore")]
		public static void Restore(uint state) => InterruptController.RestoreInterrupts(state);

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::MemoryBarrier")]
		public static void MemoryBarrier() => Native.Fence();
	}

	[NoSafePoint]
	public static class SchedulerPlug
	{
		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SupportsMonitorOwnershipAccounting")]
		public static bool SupportsMonitorOwnershipAccounting() => true;

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::GetProcessorSlotCount")]
		public static int GetProcessorSlotCount() => 1;

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::GetProcessorIndex")]
		public static int GetProcessorIndex() => 0;

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::Start")]
		public static void Start()
		{
			Native.DisableInterrupts();
			InterruptController.ConfigureSchedulerTimer();
			Native.TriggerSchedulerStart();
		}

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::Yield")]
		public static void Yield() => Native.TriggerSchedulerYield();

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::Idle")]
		public static void Idle() => Native.Wfi();

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SignalTermination")]
		public static void SignalTermination() => Native.TriggerThreadTermination();

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SignalSystemCall")]
		public static object SignalSystemCall()
		{
			Native.TriggerSchedulerSystemCall();
			return null;
		}

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SwitchToThread")]
		public static void SwitchToThread(Thread thread) => Native.SwitchContext(thread.StackStatePointer);

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SetupThreadStack")]
		public static Pointer SetupThreadStack(Pointer stackTop, Pointer methodAddress, Pointer termAddress)
		{
			var frame = stackTop - TrapFrame.Size;
			for (var offset = 0u; offset < TrapFrame.Size; offset += 8)
				frame.Store64(offset, 0UL);

			frame.Store64(ThreadFrameLayout.TerminationRegisterOffset, termAddress.ToUInt64());
			frame.Store64(ThreadFrameLayout.EntryRegisterOffset, ThreadFrameLayout.InitialFramePointer(stackTop.ToUInt64()));
			frame.Store64(TrapFrame.StackPointerOffset, ThreadFrameLayout.InitialStackPointer(stackTop.ToUInt64()));
			frame.Store64(TrapFrame.ExceptionPCOffset, methodAddress.ToUInt64());
			frame.Store64(TrapFrame.StatusOffset, ThreadFrameLayout.InitialStatus);
			frame.Store64(TrapFrame.FloatingPointControlOffset, 0UL);
			return frame;
		}

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SetReturnObject")]
		public static void SetReturnObject(Pointer stackTop, Pointer value) =>
			(stackTop - TrapFrame.Size).Store64(TrapFrame.RegisterOffset(10), value.ToUInt64());
	}

	public static class PageTablePlug
	{
		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::GetPageShift")]
		public static uint GetPageShift() => 12;
	}

	public static class SerialPlug
	{
		[Plug("Mosa.Kernel.BareMetal.Platform+Serial::Setup")]
		public static void Setup(int serial) => SerialController.Setup();

		[Plug("Mosa.Kernel.BareMetal.Platform+Serial::Write")]
		public static void Write(int serial, byte data) => SerialController.Write(data);

		[Plug("Mosa.Kernel.BareMetal.Platform+Serial::Read")]
		public static byte Read(int serial) => SerialController.Read();

		[Plug("Mosa.Kernel.BareMetal.Platform+Serial::IsDataReady")]
		public static bool IsDataReady(int serial) => SerialController.IsDataReady();
	}
}
