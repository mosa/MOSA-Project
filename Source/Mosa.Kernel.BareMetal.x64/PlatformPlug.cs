// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.DeviceSystem.Misc;
using Mosa.Kernel.BareMetal.Intel;
using Mosa.Runtime;
using Mosa.Runtime.Plug;
using Mosa.Runtime.x64;

namespace Mosa.Kernel.BareMetal.x64;

public static class PlatformPlug
{
	public static void ForceInclude()
	{ }

	[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::InitializeRouting")]
	public static void InitializeInterruptRouting() => IoApicBootstrap.Initialize();

	[Plug("Mosa.Kernel.BareMetal.Platform::SupportsPCServices")]
	public static bool SupportsPCServices() => true;

	[Plug("Mosa.Kernel.BareMetal.Platform::TryShutdown")]
	public static bool TryShutdown() => AcpiShutdown.TryShutdown();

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
	public static void YieldForMonitor()
	{
		var state = Native.SaveAndDisableInterrupts();
		if ((state & 0x200) == 0)
			TlbShootdown.ServicePending();
		if ((state & 0x200) != 0)
		{
			Native.Sti();
			BareMetal.Scheduler.YieldForMonitor();
		}
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::Setup")]
	public static void Setup(Pointer stackFrame) => ApStartup.SetBootstrapStack(stackFrame);

	[Plug("Mosa.Kernel.BareMetal.Platform::Initialize")]
	public static void Initialize()
	{
		SSE.Setup();
		PIC.Setup();
		RTC.Setup();
		SerialController.WaitForWriteComplete(SerialController.COM1);
		SerialController.Setup(SerialController.COM1);
		CmosDiagnostics.Report();
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::ImportMemoryMap")]
	public static void ImportMemoryMap() => LimineBoot.ImportMemoryMap();

	[Plug("Mosa.Kernel.BareMetal.Platform::GetImportMemoryMapEntryCount")]
	public static uint GetImportMemoryMapEntryCount() => LimineBoot.GetImportMemoryMapEntryCount();

	[Plug("Mosa.Kernel.BareMetal.Platform::GetBootFramebufferResponse")]
	public static Pointer GetBootFramebufferResponse() => LimineBoot.FramebufferResponse;

	[Plug("Mosa.Kernel.BareMetal.Platform::StartSecondaryProcessors")]
	public static void StartSecondaryProcessors() => LimineSecondaryProcessors.Inspect();

	[Plug("Mosa.Kernel.BareMetal.Platform::EnableManagedSecondaryProcessors")]
	public static void EnableManagedSecondaryProcessors() => ApStartup.EnableManagedProcessors();

	[Plug("Mosa.Kernel.BareMetal.Platform::GetProcessorCount")]
	public static int GetProcessorCount() => ApStartup.ProcessorCount;

	[NoSafePoint]
	[Plug("Mosa.Kernel.BareMetal.Platform::IsPageFrameReleaseProtected")]
	public static bool IsPageFrameReleaseProtected(Pointer page, uint count) =>
		LimineBoot.IsBootloaderMemoryReleaseProtected(page, count) || LimineSecondaryProcessors.IsQuarantineRangeProtected(page.ToUInt64(), (ulong)count * Page.Size) ||
		PageTable.IsApicRangeProtected(page.ToUInt64(), (ulong)count * Page.Size) || PageTable.IsIoApicRangeProtected(page.ToUInt64(), (ulong)count * Page.Size);

	[Plug("Mosa.Kernel.BareMetal.Platform::IsBootMemoryRangeAvailable")]
	public static bool IsBootMemoryRangeAvailable(Pointer address, ulong size) => LimineBoot.IsBootMemoryRangeAvailable(address, size);

	[Plug("Mosa.Kernel.BareMetal.Platform::GetVirtualAddressFromPhysical")]
	public static Pointer GetVirtualAddressFromPhysical(Pointer address) => LimineBoot.GetVirtualAddressFromPhysical(address);

	[Plug("Mosa.Kernel.BareMetal.Platform::IsDirectMapRangeWritable")]
	public static bool IsDirectMapRangeWritable(Pointer address, uint size)
	{
		var physical = address.ToUInt64();
		if (size == 0 || physical > ulong.MaxValue - (size - 1))
			return false;
		var mapped = LimineBoot.GetVirtualAddressFromPhysical(address);
		if (mapped.IsNull || !PageTable.IsWritableRange(mapped, size))
			return false;
		var last = (physical + size - 1) & ~0xFFFUL;
		for (var page = physical & ~0xFFFUL; ; page += 0x1000)
		{
			var virtualPage = LimineBoot.GetVirtualAddressFromPhysical(new Pointer(page));
			if (virtualPage.IsNull || !PageTable.TryGetPhysicalAddressFromVirtual(virtualPage, out var actual) || actual.ToUInt64() != page)
				return false;
			if (page == last)
				return true;
		}
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::GetBootReservedRegion")]
	public static AddressRange GetBootReservedRegion() => new(LimineBoot.BootReserveAddress, 16 * 1024 * 1024);

	[Plug("Mosa.Kernel.BareMetal.Platform::GetInitialGCMemoryPool")]
	public static AddressRange GetInitialGCMemoryPool() => new(LimineBoot.InitialHeapAddress, 64 * 1024 * 1024);

	[Plug("Mosa.Kernel.BareMetal.Platform::GetPlatformArchitecture")]
	public static PlatformArchitecture GetPlatformArchitecture() => PlatformArchitecture.X64;

	[Plug("Mosa.Kernel.BareMetal.Platform::Pause")]
	public static void Pause() => Native.Pause();

	[Plug("Mosa.Kernel.BareMetal.Platform::ConsoleWrite")]
	public static void ConsoleWrite(byte c) => LimineBoot.WriteConsole(c);

	[Plug("Mosa.Kernel.BareMetal.Platform::IsDebugOutputAvailable")]
	public static bool IsDebugOutputAvailable() => BootSettings.EnableDebugOutput;

	[Plug("Mosa.Kernel.BareMetal.Platform::DebugWrite")]
	public static void DebugWrite(byte c)
	{
		if (BootSettings.EnableDebugOutput)
			Serial.Write(SerialController.COM1, c);
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::GetPerformanceCounterFrequency")]
	public static uint GetPerformanceCounterFrequency() => FirmwarePerformanceTimer.IsAvailable ? FirmwarePerformanceTimer.Frequency : 0;

	[Plug("Mosa.Kernel.BareMetal.Platform::GetPerformanceCounterMask")]
	public static uint GetPerformanceCounterMask() => FirmwarePerformanceTimer.CounterMask;

	[Plug("Mosa.Kernel.BareMetal.Platform::ReadPerformanceCounter")]
	public static uint ReadPerformanceCounter() => FirmwarePerformanceTimer.IsAvailable ? FirmwarePerformanceTimer.ReadCounter() : 0;

	[Plug("Mosa.Kernel.BareMetal.Platform::TryGetTime")]
	public static bool TryGetTime(out Time time)
	{
		time = new(
			RTC.BCDToBinary(RTC.Second),
			RTC.BCDToBinary(RTC.Minute),
			RTC.BCDToBinary(RTC.Hour),
			RTC.BCDToBinary(RTC.Day),
			RTC.BCDToBinary(RTC.Month),
			(ushort)(RTC.BCDToBinary(RTC.Century) * 100 + RTC.BCDToBinary(RTC.Year)));
		return true;
	}

	public static class PageTablePlug
	{
		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::Setup")]
		public static void Setup() => PageTable.Setup();

		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::GetPageShift")]
		public static uint GetPageShift() => 12;

		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::Initialize")]
		public static void Initialize() => PageTable.Initialize();

		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::Enable")]
		public static void Enable() => PageTable.Enable();

		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::FindAvailableVirtualPage")]
		public static ulong FindAvailableVirtualPage(ulong startPage, uint count, ulong maximumPage) => PageTable.FindAvailableVirtualPage(startPage, count, maximumPage);

		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::MapVirtualAddressToPhysical")]
		public static void MapVirtualAddressToPhysical(Pointer virtualAddress, Pointer physicalAddress, bool present = true) => PageTable.MapVirtualAddressToPhysical(virtualAddress, physicalAddress, present);

		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::SetPageAccessible")]
		public static bool SetPageAccessible(Pointer virtualAddress, bool accessible) => PageTable.SetPageAccessible(virtualAddress, accessible);

		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::TryGetPhysicalAliases")]
		public static bool TryGetPhysicalAliases(Pointer physicalAddress, ulong[] addresses, out int count) => PageTable.TryGetPhysicalAliases(physicalAddress, addresses, out count);

		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::GetTlbShootdownCounters")]
		public static TlbShootdownCounters GetTlbShootdownCounters() => TlbShootdown.Counters;

		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::GetPhysicalAddressFromVirtual")]
		public static Pointer GetPhysicalAddressFromVirtual(Pointer virtualAddress) => PageTable.GetPhysicalAddressFromVirtual(virtualAddress);
	}

	public static class InterruptPlug
	{
		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::Initialize")]
		public static void Initialize() => IDT.Setup();

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::SetHandler")]
		public static void SetHandler(InterruptHandler handler) => IDT.SetInterruptHandler(handler);

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::SupportsDeferredDispatch")]
		public static bool SupportsDeferredDispatch() => true;

		[NoSafePoint]
		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::GetDeviceIRQ")]
		public static int GetDeviceIRQ(uint interrupt) => IoApicInterrupts.IsActive
			? IoApicInterrupts.GetRouteForVector(interrupt)
			: interrupt is >= 0x20 and < 0x30 ? (int)(interrupt - 0x20) : -1;

		[NoSafePoint]
		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::IsIoApicVector")]
		public static bool IsIoApicVector(uint interrupt) => IoApicInterrupts.GetRouteForVector(interrupt) >= 0;

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::ResolveDeviceIRQ")]
		public static int ResolveDeviceIRQ(uint interrupt, bool isa) => IoApicInterrupts.Resolve(interrupt, isa);

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::ConfigureDeviceIRQ")]
		public static bool ConfigureDeviceIRQ(byte route, bool activeLow, bool levelTriggered, bool firstHandler)
			=> IoApicInterrupts.Configure(route, activeLow, levelTriggered, firstHandler);

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::TryTargetIRQ")]
		public static bool TryTargetIRQ(uint globalInterrupt, int processorSlot) => IoApicInterrupts.TryTarget(globalInterrupt, processorSlot);

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::TryMaskIRQ")]
		public static bool TryMaskIRQ(uint globalInterrupt, bool masked) => IoApicInterrupts.TryMask(globalInterrupt, masked);

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::GetIRQVector")]
		public static int GetIRQVector(uint globalInterrupt) => IoApicInterrupts.GetVector(globalInterrupt);

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::Enable")]
		public static void Enable() => Native.Sti();

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::Disable")]
		public static void Disable() => Native.Cli();

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::EnableIRQ")]
		public static void EnableIRQ(byte irq) => IoApicInterrupts.SetMasked(irq, false);

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::DisableIRQ")]
		public static void DisableIRQ(byte irq) => IoApicInterrupts.SetMasked(irq, true);

		[NoSafePoint]
		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::SaveAndDisable")]
		public static uint SaveAndDisable() => (uint)Native.SaveAndDisableInterrupts();

		[NoSafePoint]
		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::Restore")]
		public static void Restore(uint state)
		{
			if ((state & 0x200) != 0)
				Native.Sti();
			else
				Native.Cli();
		}

		[NoSafePoint]
		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::ServicePendingShootdown")]
		public static void ServicePendingShootdown() => TlbShootdown.ServicePending();

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::MemoryBarrier")]
		public static void MemoryBarrier()
		{
			var barrier = 0;
			System.Threading.Interlocked.Exchange(ref barrier, 0);
		}
	}

	public static class IOPlug
	{
		[NoSafePoint]
		[Plug("Mosa.Kernel.BareMetal.Platform+IO::In8")]
		public static byte In8(ushort address) => Native.In8(address);

		[Plug("Mosa.Kernel.BareMetal.Platform+IO::In16")]
		public static ushort In16(ushort address) => Native.In16(address);

		[Plug("Mosa.Kernel.BareMetal.Platform+IO::In32")]
		public static uint In32(ushort address) => Native.In32(address);

		[NoSafePoint]
		[Plug("Mosa.Kernel.BareMetal.Platform+IO::Out8")]
		public static void Out8(ushort address, byte data) => Native.Out8(address, data);

		[Plug("Mosa.Kernel.BareMetal.Platform+IO::Out16")]
		public static void Out16(ushort address, ushort data) => Native.Out16(address, data);

		[Plug("Mosa.Kernel.BareMetal.Platform+IO::Out32")]
		public static void Out32(ushort address, uint data) => Native.Out32(address, data);
	}

	[NoSafePoint]
	public static class SchedulerPlug
	{
		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::GetProcessorSlotCount")]
		public static int GetProcessorSlotCount() => ApStartup.ProcessorCount;

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::GetProcessorIndex")]
		public static int GetProcessorIndex() => ApStartup.GetProcessorIndex();

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SupportsMonitorOwnershipAccounting")]
		public static bool SupportsMonitorOwnershipAccounting() => true;

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::Start")]
		public static void Start() => Scheduler.Start();

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::Yield")]
		public static void Yield() => Scheduler.Yield();

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::Idle")]
		public static void Idle() => Scheduler.Idle();

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SupportsIdleWakeup")]
		public static bool SupportsIdleWakeup() => GetProcessorSlotCount() > 1;

		[MethodImpl(MethodImplOptions.NoInlining)]
		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::EnableInterruptsAndHalt")]
		public static void EnableInterruptsAndHalt() => SchedulerNativeMethods.EnableInterruptsAndHalt();

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::WakeProcessor")]
		public static bool WakeProcessor(int processor) => ApStartup.TryGetApicId(processor, out var apicId) &&
			LocalAPIC.TrySendFixed(ApStartup.ApicMapping, apicId, InterruptVector.Reschedule);

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SignalTermination")]
		public static void SignalTermination() => Scheduler.SignalTermination();

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SignalSystemCall")]
		public static object SignalSystemCall() => Scheduler.SignalSystemCall();

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SwitchToThread")]
		public static void SwitchToThread(Thread thread) => Scheduler.SwitchToThread(thread);

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SetupThreadStack")]
		public static Pointer SetupThreadStack(Pointer stackTop, Pointer methodAddress, Pointer termAddress) => Scheduler.SetupThreadStack(stackTop, methodAddress, termAddress);
	}

	[NoSafePoint]
	public static class SerialPlug
	{
		[Plug("Mosa.Kernel.BareMetal.Platform+Serial::Setup")]
		public static void Setup(int serial) => SerialController.Setup((ushort)serial);

		[Plug("Mosa.Kernel.BareMetal.Platform+Serial::Write")]
		public static void Write(int serial, byte data) => SerialController.Write((ushort)serial, data);

		[Plug("Mosa.Kernel.BareMetal.Platform+Serial::Read")]
		public static byte Read(int serial) => SerialController.Read((ushort)serial);

		[Plug("Mosa.Kernel.BareMetal.Platform+Serial::IsDataReady")]
		public static bool IsDataReady(int serial) => SerialController.IsDataReady((ushort)serial);
	}
}
