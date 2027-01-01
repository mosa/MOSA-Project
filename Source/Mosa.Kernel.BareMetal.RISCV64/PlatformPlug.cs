// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Framework.MMIO;
using Mosa.DeviceSystem.Misc;
using Mosa.DeviceDriver.VirtIO;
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
	private const uint FixedMemoryMapEntryCount = 4;
	private static SerialConsoleInput consoleInput;
	private static RISCV64MMIOPlatformInventory mmioInventory;

	public static void ForceInclude()
	{ }

	[Plug("Mosa.Kernel.BareMetal.Platform::Setup")]
	public static void Setup(Pointer stackFrame)
	{
		BootOptions.SetupStaticOptions();
		var bootInfo = Native.GetBootInfo();
		PlatformInventory.Initialize(new RISCV64BootInfo
		{
			BootHartId = bootInfo.Load64(0),
			DeviceTreeAddress = bootInfo.Load64(8),
			ImageEnd = bootInfo.Load64(16),
			InitialStackAddress = bootInfo.Load64(24),
			ImageStart = bootInfo.Load64(32),
		});
		RISCV64Clock.Initialize(PlatformInventory.TimerFrequency);
		SerialController.Setup();
		if (PlatformInventory.RamfbRequested && !PlatformInventory.RamfbConfigured)
		{
			Debug.Enable();
			Debug.WriteLine("M1 E display ramfb.configuration_failed arch=riscv64");
			Debug.Fatal();
		}
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::Initialize")]
	public static void Initialize()
	{
		consoleInput = new SerialConsoleInput();
		ScreenConsole.SetInput(consoleInput);
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::GetAvailableMemoryRange")]
	public static AddressRange GetAvailableMemoryRange() => new(PlatformInventory.AvailableAddress, PlatformInventory.AvailableSize);

	[Plug("Mosa.Kernel.BareMetal.Platform::GetImportMemoryMapEntryCount")]
	public static uint GetImportMemoryMapEntryCount()
	{
		var deviceTreeEntries = PlatformInventory.DeviceTreeSize != 0 ? 1u : 0u;
		return FixedMemoryMapEntryCount + deviceTreeEntries + PlatformInventory.ReservationCount;
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::ImportMemoryMap")]
	public static void ImportMemoryMap()
	{
		BootMemoryMap.SetMemoryMap(new Pointer(PlatformInventory.RamAddress), PlatformInventory.RamSize, BootMemoryType.Available);
		BootMemoryMap.SetMemoryMap(new Pointer(PlatformInventory.RamAddress), PlatformInventory.ImageEnd - PlatformInventory.RamAddress, BootMemoryType.Kernel);
		BootMemoryMap.SetMemoryMap(new Pointer(PlatformInventory.AvailableAddress), PlatformInventory.AvailableSize, BootMemoryType.Available);
		BootMemoryMap.SetMemoryMap(new Pointer(PlatformInventory.BootStackAddress), PlatformInventory.BootStackSize, BootMemoryType.Kernel);
		if (PlatformInventory.DeviceTreeSize != 0)
			BootMemoryMap.SetMemoryMap(new Pointer(PlatformInventory.DeviceTreeAddress), PlatformInventory.DeviceTreeSize, BootMemoryType.Reserved);
		for (var index = 0; index < (int)PlatformInventory.ReservationCount; index++)
		{
			var reservation = PlatformInventory.GetReservation(index);
			BootMemoryMap.SetMemoryMap(new Pointer(reservation.Address), reservation.Size, BootMemoryType.Reserved);
		}
		BootMemoryMap.SetPhysicalMemoryEnd(new Pointer(PlatformInventory.RamEnd));
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::GetBootFramebufferRange")]
	public static AddressRange GetBootFramebufferRange() => new(PlatformInventory.FramebufferAddress, PlatformInventory.FramebufferSize);

	[Plug("Mosa.Kernel.BareMetal.Platform::GetBootFramebufferWorkspaceRange")]
	public static AddressRange GetBootFramebufferWorkspaceRange() => new(PlatformInventory.FramebufferWorkspaceAddress, PlatformInventory.FramebufferWorkspaceSize);

	[Plug("Mosa.Kernel.BareMetal.Platform::GetLinearFramebuffer")]
	public static LinearFramebufferInfo GetLinearFramebuffer() => PlatformInventory.RamfbConfigured
		? new LinearFramebufferInfo(new Pointer(PlatformInventory.FramebufferAddress), RamfbProtocol.Width, RamfbProtocol.Height, RamfbProtocol.Pitch)
		: default;

	[Plug("Mosa.Kernel.BareMetal.Platform::GetBootReservedRegion")]
	public static AddressRange GetBootReservedRegion() => new(PlatformInventory.BootReservedAddress, PlatformInventory.BootReservedSize);

	[Plug("Mosa.Kernel.BareMetal.Platform::GetInitialGCMemoryPool")]
	public static AddressRange GetInitialGCMemoryPool() => new(PlatformInventory.InitialGCAddress, PlatformInventory.InitialGCSize);

	[Plug("Mosa.Kernel.BareMetal.Platform::GetPlatformArchitecture")]
	public static PlatformArchitecture GetPlatformArchitecture() => PlatformArchitecture.RISCV64;

	[Plug("Mosa.Kernel.BareMetal.Platform::GetMMIOPlatformInventory")]
	public static IMMIOPlatformInventory GetMMIOPlatformInventory()
	{
		if (!PlatformInventory.VirtIOEnabled)
			return null;
		mmioInventory ??= new RISCV64MMIOPlatformInventory();
		return mmioInventory;
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::GetMMIODeviceIdentityReader")]
	public static IMMIODeviceIdentityReader GetMMIODeviceIdentityReader() => GetMMIOPlatformInventory() as IMMIODeviceIdentityReader;

	[Plug("Mosa.Kernel.BareMetal.Platform::GetMMIODeviceRegisterAccess")]
	public static IVirtIODeviceRegisterAccess GetMMIODeviceRegisterAccess() =>
		PlatformInventory.VirtIOEnabled ? RISCV64MMIODeviceRegisterAccess.Instance : null;

	[Plug("Mosa.Kernel.BareMetal.Platform::IsDirectMapRangeWritable")]
	public static bool IsDirectMapRangeWritable(Pointer address, uint size)
	{
		var start = address.ToUInt64();
		if (!PlatformInventory.VirtIOEnabled || size == 0 || start > ulong.MaxValue - size)
			return false;
		var end = start + size;
		if (start < PlatformInventory.RamAddress || end > PlatformInventory.RamEnd ||
			start < PlatformInventory.ImageEnd || Overlaps(start, end, PlatformInventory.InitialGCAddress, PlatformInventory.InitialGCAddress + PlatformInventory.InitialGCSize) ||
			Overlaps(start, end, PlatformInventory.BootReservedAddress, PlatformInventory.BootStackAddress + PlatformInventory.BootStackSize) ||
			Overlaps(start, end, PlatformInventory.DeviceTreeAddress, PlatformInventory.DeviceTreeAddress + PlatformInventory.DeviceTreeSize) ||
			Overlaps(start, end, PlatformInventory.FramebufferAddress, PlatformInventory.FramebufferAddress + PlatformInventory.FramebufferSize) ||
			Overlaps(start, end, PlatformInventory.FramebufferWorkspaceAddress, PlatformInventory.FramebufferWorkspaceAddress + PlatformInventory.FramebufferWorkspaceSize))
			return false;
		for (var index = 0; index < (int)PlatformInventory.ReservationCount; index++)
		{
			var reservation = PlatformInventory.GetReservation(index);
			if (Overlaps(start, end, reservation.Address, reservation.Address + reservation.Size))
				return false;
		}
		return true;
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::IsDeviceMappingRangeAllowed")]
	public static bool IsDeviceMappingRangeAllowed(ulong address, ulong size) => PlatformInventory.IsMmioDeviceRange(address, size);

	private static bool Overlaps(ulong firstStart, ulong firstEnd, ulong secondStart, ulong secondEnd) =>
		secondStart != 0 && secondEnd > secondStart && firstStart < secondEnd && secondStart < firstEnd;

	[Plug("Mosa.Kernel.BareMetal.Platform::GetProcessorCount")]
	public static int GetProcessorCount() => 1;

	[Plug("Mosa.Kernel.BareMetal.Platform::TryGetUptime")]
	public static bool TryGetUptime(out ulong tenths) => RISCV64Clock.TryGetUptime(out tenths);

	[Plug("Mosa.Kernel.BareMetal.Platform::GetPerformanceCounterFrequency")]
	public static uint GetPerformanceCounterFrequency() => RISCV64Clock.GetPerformanceCounterFrequency();

	[Plug("Mosa.Kernel.BareMetal.Platform::GetPerformanceCounterMask")]
	public static uint GetPerformanceCounterMask() => RISCV64Clock.GetPerformanceCounterMask();

	[Plug("Mosa.Kernel.BareMetal.Platform::ReadPerformanceCounter")]
	public static uint ReadPerformanceCounter() => RISCV64Clock.ReadPerformanceCounter();

	[Plug("Mosa.Kernel.BareMetal.Platform::TryGetTime")]
	public static bool TryGetTime(out Time time) => GoldfishRtc.TryGetTime(out time);

	[Plug("Mosa.Kernel.BareMetal.Platform::Pause")]
	public static void Pause() => Native.Nop();

	[Plug("Mosa.Kernel.BareMetal.Platform::TryShutdown")]
	public static bool TryShutdown()
	{
		if (!PlatformInventory.Discovered || PlatformInventory.PoweroffAddress != 0x100000 || PlatformInventory.PoweroffValue != 0x5555)
			return false;
		var interruptState = Native.SaveAndDisableInterrupts();
		var poweroff = new Pointer(PlatformInventory.PoweroffAddress);
		Native.MmioStore32(poweroff, PlatformInventory.PoweroffValue);
		Native.DeviceFence();
		Native.RestoreInterrupts(interruptState);
		return false;
	}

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
		public static void MemoryBarrier() => Native.DeviceFence();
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
		public static void SwitchToThread(Thread thread)
		{
			Native.SetTrapStackTop(thread.StackTop);
			Native.SwitchContext(thread.StackStatePointer);
		}

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SetupThreadStack")]
		public static Pointer SetupThreadStack(Pointer stackTop, Pointer methodAddress, Pointer termAddress)
		{
			var initialStack = new Pointer(ThreadFrameLayout.InitialStackPointer(stackTop.ToUInt64()));
			initialStack.Store64(0, 0UL);
			initialStack.Store64(8, 0UL);
			var frame = stackTop - TrapFrame.Size;
			for (var offset = 0u; offset < TrapFrame.Size; offset += 8)
				frame.Store64(offset, 0UL);

			frame.Store64(ThreadFrameLayout.TerminationRegisterOffset, termAddress.ToUInt64());
			frame.Store64(ThreadFrameLayout.EntryRegisterOffset, ThreadFrameLayout.InitialFramePointer(stackTop.ToUInt64()));
			frame.Store64(TrapFrame.RegisterOffset(4), stackTop.ToUInt64());
			frame.Store64(TrapFrame.StackPointerOffset, initialStack.ToUInt64());
			frame.Store64(TrapFrame.ExceptionPCOffset, methodAddress.ToUInt64());
			frame.Store64(TrapFrame.StatusOffset, ThreadFrameLayout.InitialStatus);
			frame.Store64(TrapFrame.FloatingPointControlOffset, 0UL);
			return frame;
		}

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SetupThreadTarget")]
		public static void SetupThreadTarget(Pointer stackTop, Pointer target) =>
			new Pointer(ThreadFrameLayout.InitialStackPointer(stackTop.ToUInt64())).Store64(0, target.ToUInt64());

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
