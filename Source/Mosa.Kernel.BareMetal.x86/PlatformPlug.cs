// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using System.Text;
using Mosa.DeviceSystem.Misc;
using Mosa.Kernel.BareMetal.Intel;
using Mosa.Runtime;
using Mosa.Runtime.Plug;
using Mosa.Runtime.x86;

namespace Mosa.Kernel.BareMetal.x86;

public static class PlatformPlug
{
	private const uint BootReservedAddress = 0x02FC0000;
	private const uint BootReservedSize = 64 * 4096;
	private const uint InitialGCMemoryPoolAddress = 0x03000000;  // @ 48MB
	private const uint InitialGCMemoryPoolSize = 16 * 1024 * 1024;  // [Size=16MB]

	public static void ForceInclude()
	{ }

	[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::InitializeRouting")]
	public static void InitializeInterruptRouting() => IoApicBootstrap.Initialize();

	[Plug("Mosa.Kernel.BareMetal.Platform::SupportsPCServices")]
	public static bool SupportsPCServices() => true;

	[Plug("Mosa.Kernel.BareMetal.Platform::SupportsEarlyPCIDiagnostics")]
	public static bool SupportsEarlyPCIDiagnostics() => true;

	[NoSafePoint]
	[Plug("Mosa.Runtime.MonitorSupport::GetCurrentOwner")]
	public static uint GetMonitorOwner() => BareMetal.Scheduler.CurrentMonitorOwner;

	[NoSafePoint]
	[Plug("Mosa.Runtime.MonitorSupport::OnAcquired")]
	public static void MonitorAcquired(uint owner) => BareMetal.Scheduler.RecordMonitorAcquired(owner);

	[NoSafePoint]
	[Plug("Mosa.Runtime.MonitorSupport::OnReleased")]
	public static void MonitorReleased(uint owner) => BareMetal.Scheduler.RecordMonitorReleased(owner);

	[Plug("System.Threading.Thread::Yield")]
	public static bool ThreadYield()
	{
		BareMetal.Scheduler.YieldForMonitor();
		return true;
	}

	[NoSafePoint]
	[Plug("Mosa.Runtime.MonitorSupport::OnContention")]
	public static void YieldForMonitor()
	{
		var state = InterruptState.SaveAndDisable();
		if ((state & 0x200) == 0)
			TlbShootdown.ServicePending();
		InterruptState.Restore(state);
		if ((state & 0x200) != 0)
			BareMetal.Scheduler.YieldForMonitor();
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::Setup")]
	public static void Setup(Pointer stackFrame)
	{
		Debug.WriteLineM1("D", "boot", "x86_platform.setup.begin");

		var eax = stackFrame.Load32(-4);
		var ebx = stackFrame.LoadPointer(-16);

		ProcessorTopology.SetBootstrapStackFrame(stackFrame);
		if (eax == BootProtocolMarker.Pvh)
			Multiboot.SetupPvh(ebx);
		else
			Multiboot.Setup(ebx, eax);
		Debug.WriteLineM1("D", "boot", "x86_platform.setup.complete");
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::Initialize")]
	public static void Initialize()
	{
		Debug.WriteLineM1("D", "boot", "x86_platform.initialize.begin");

		SSE.Setup();
		PIC.Setup();
		RTC.Setup();

		if (BootSettings.EnableDebugOutput)
		{
			SerialController.Setup(SerialController.COM1);
		}

		if (Multiboot.Protocol == BootProtocol.Pvh)
			Debug.WriteLineM1("W", "firmware", "cmos.clock_unavailable");
		else
			CmosDiagnostics.Report();

		BiosInformation.Report();
		AcpiProcessorDiscovery.Discover();

		Debug.WriteLineM1("D", "boot", "x86_platform.initialize.complete");
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::ReportStartupCpuFeatures")]
	public static void ReportStartupCpuFeatures()
	{
		var maximumLeaf = Native.CpuIdEAX(0, 0);
		var vendor = new StringBuilder(12);
		AppendCpuVendorRegister(vendor, Native.CpuIdEBX(0, 0));
		AppendCpuVendorRegister(vendor, Native.CpuIdEDX(0, 0));
		AppendCpuVendorRegister(vendor, Native.CpuIdECX(0, 0));
		Debug.WriteLineM1("I", "cpu", "identity.vendor", "value", vendor.ToString());

		var maximumExtendedLeaf = Native.CpuIdEAX(0x80000000, 0);
		Debug.WriteLineM1("I", "cpu", "identity.max_leaves", "basic", maximumLeaf, "extended", (ulong)maximumExtendedLeaf);
		if (maximumLeaf >= 1)
		{
			var signature = Native.CpuIdEAX(1, 0);
			var baseFamily = (signature >> 8) & 0xF;
			var baseModel = (signature >> 4) & 0xF;
			var extendedFamily = (signature >> 20) & 0xFF;
			var extendedModel = (signature >> 16) & 0xF;
			var family = baseFamily == 0xF ? baseFamily + extendedFamily : baseFamily;
			var model = baseFamily is 0x6 or 0xF ? (extendedModel << 4) | baseModel : baseModel;
			var leaf1Ebx = Native.CpuIdEBX(1, 0);
			Debug.WriteLineM1("I", "cpu", "identity.signature", "value", (ulong)signature);
			Debug.WriteLineM1("I", "cpu", "identity.family_model", "family", (ulong)family, "model", (ulong)model);
			Debug.WriteLineM1("I", "cpu", "identity.stepping", "value", (ulong)(signature & 0xF));
			Debug.WriteLineM1("I", "cpu", "identity.topology", "apic_id", (ulong)(leaf1Ebx >> 24), "logical_processors_per_package", (ulong)((leaf1Ebx >> 16) & 0xFF));

			var coreCount = 0u;
			if (vendor.ToString() == "GenuineIntel" && maximumLeaf >= 4)
			{
				var cacheParameters = Native.CpuIdEAX(4, 0);
				if (cacheParameters != 0)
					coreCount = ((cacheParameters >> 26) & 0x3F) + 1;
			}
			else if (maximumExtendedLeaf >= 0x80000008)
			{
				coreCount = (Native.CpuIdECX(0x80000008, 0) & 0xFF) + 1;
			}

			Debug.WriteLineM1("I", "cpu", "identity.cores", "physical_per_package", (ulong)coreCount);
		}

		if (maximumExtendedLeaf >= 0x80000004)
		{
			var brand = new StringBuilder(48);
			for (var leaf = 0x80000002u; leaf <= 0x80000004; leaf++)
			{
				AppendCpuBrandRegister(brand, Native.CpuIdEAX(leaf, 0));
				AppendCpuBrandRegister(brand, Native.CpuIdEBX(leaf, 0));
				AppendCpuBrandRegister(brand, Native.CpuIdECX(leaf, 0));
				AppendCpuBrandRegister(brand, Native.CpuIdEDX(leaf, 0));
			}

			Debug.WriteLineM1("I", "cpu", "identity.brand", "value", brand.ToString().TrimEnd());
		}

		var leaf1 = maximumLeaf >= 1 ? Native.CpuIdECX(1, 0) : 0;
		var leaf7 = maximumLeaf >= 7 ? Native.CpuIdEBX(7, 0) : 0;

		Debug.WriteLineM1("I", "cpu", "features.x86", "bmi1", (leaf7 & 8u) != 0 ? 1UL : 0UL, "bmi2", (leaf7 & 256u) != 0 ? 1UL : 0UL);
		Debug.WriteLineM1("I", "cpu", "features.x86_extended", "sse41", (leaf1 & 0x80000u) != 0 ? 1UL : 0UL, "popcnt", (leaf1 & 0x800000u) != 0 ? 1UL : 0UL);
		Debug.WriteLineM1("D", "cpu", "control.x86", "cr0_em", (Native.GetCR0() & 4u) != 0 ? 1UL : 0UL, "cr4_osfxsr", (Native.GetCR4() & 0x200u) != 0 ? 1UL : 0UL);
	}

	private static void AppendCpuVendorRegister(StringBuilder value, uint register)
	{
		for (var index = 0; index < 4; index++)
			value.Append((char)(byte)(register >> (index * 8)));
	}

	private static void AppendCpuBrandRegister(StringBuilder value, uint register)
	{
		for (var index = 0; index < 4; index++)
		{
			var character = (byte)(register >> (index * 8));
			value.Append(character is >= 32 and <= 126 ? (char)character : '?');
		}
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::GetBootReservedRegion")]
	public static AddressRange GetBootReservedRegion() => new AddressRange(BootReservedAddress, BootReservedSize);

	[Plug("Mosa.Kernel.BareMetal.Platform::IsBootMemoryRangeAvailable")]
	public static bool IsBootMemoryRangeAvailable(Pointer address, ulong size)
	{
		if (Multiboot.Protocol == BootProtocol.Pvh)
			return Multiboot.Pvh.IsRangeAvailableToKernel(address, size);
		return Multiboot.V1.IsAvailable
			? Multiboot.V1.IsRangeAvailableToKernel(address, size)
			: Multiboot.V2.IsAvailable && Multiboot.V2.IsRangeAvailableToKernel(address, size);
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::StartSecondaryProcessors")]
	public static void StartSecondaryProcessors()
	{
		ProcessorTopologyDiscovery.CaptureCurrentProcessor();
		ApStartup.Start();
		ProcessorTopology.InitializeSchedulerLookup();
		ProcessorTopology.PublishSchedulerTopology();
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::EnableManagedSecondaryProcessors")]
	public static void EnableManagedSecondaryProcessors()
	{
		ApStartup.EnableManagedProcessors();
		PageTable.UnmapZeroPage();
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::GetProcessorCount")]
	public static int GetProcessorCount() => ProcessorTopology.OnlineProcessorCount;

	[Plug("Mosa.Kernel.BareMetal.Platform::ReserveTrampolinePage")]
	public static void ReserveTrampolinePage() => ProcessorTopology.ReserveTrampolineCandidates();

	[Plug("Mosa.Kernel.BareMetal.Platform::IsPageFrameReleaseProtected")]
	public static bool IsPageFrameReleaseProtected(Pointer address, uint count) => PageTable.IsStartupFrameReleaseProtected(address, count);

	[Plug("Mosa.Kernel.BareMetal.Platform::IsDirectMapRangeWritable")]
	public static bool IsDirectMapRangeWritable(Pointer address, uint size) => PageTable.IsWritableIdentityRange(address, size);

	[Plug("Mosa.Kernel.BareMetal.Platform::IsDeviceMappingRangeAllowed")]
	public static bool IsDeviceMappingRangeAllowed(ulong address, ulong size)
	{
		if (!BootMemory.BootMemoryMapMath.IsDeviceRangeAllowed(address, size, 0, 1))
			return false;
		for (var index = 0u; index < BootMemory.BootMemoryMap.GetBootMemoryMapEntryCount(); index++)
		{
			var entry = BootMemory.BootMemoryMap.GetBootMemoryMapEntry(index);
			if (entry.Type != BootMemory.BootMemoryType.Reserved &&
				!BootMemory.BootMemoryMapMath.IsDeviceRangeAllowed(address, size, entry.StartAddress.ToUInt64(), entry.Size))
				return false;
		}
		return true;
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::Pause")]
	public static void Pause() => Native.Pause();

	[Plug("Mosa.Kernel.BareMetal.Platform::GetInitialGCMemoryPool")]
	public static AddressRange GetInitialGCMemoryPool() => new AddressRange(InitialGCMemoryPoolAddress, InitialGCMemoryPoolSize);

	[Plug("Mosa.Kernel.BareMetal.Platform::GetPlatformArchitecture")]
	public static PlatformArchitecture GetPlatformArchitecture() => PlatformArchitecture.X86;

	[Plug("Mosa.Kernel.BareMetal.Platform::ConsoleWrite")]
	public static void ConsoleWrite(byte c) => VGAConsole.Write(c);

	[Plug("Mosa.Kernel.BareMetal.Platform::IsDebugOutputAvailable")]
	public static bool IsDebugOutputAvailable() => BootSettings.EnableDebugOutput;

	[Plug("Mosa.Kernel.BareMetal.Platform::DebugWrite")]
	public static void DebugWrite(byte c)
	{
		if (BootSettings.EnableDebugOutput)
		{
			SerialController.Write(SerialController.COM1, c);
		}
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::TryGetUptime")]
	public static bool TryGetUptime(out ulong tenths) => BootClock.TryRead(out tenths);

	[Plug("Mosa.Kernel.BareMetal.Platform::GetPerformanceCounterFrequency")]
	public static uint GetPerformanceCounterFrequency() => FirmwarePerformanceTimer.IsAvailable ? FirmwarePerformanceTimer.Frequency : PitPerformanceTimer.IsAvailable ? PitPerformanceTimer.Frequency : 0;

	[Plug("Mosa.Kernel.BareMetal.Platform::GetPerformanceCounterMask")]
	public static uint GetPerformanceCounterMask() => FirmwarePerformanceTimer.IsAvailable ? FirmwarePerformanceTimer.CounterMask : PitPerformanceTimer.IsAvailable ? PitPerformanceTimer.CounterMask : 0;

	[Plug("Mosa.Kernel.BareMetal.Platform::ReadPerformanceCounter")]
	public static uint ReadPerformanceCounter() => FirmwarePerformanceTimer.IsAvailable ? FirmwarePerformanceTimer.ReadCounter() : PitPerformanceTimer.ReadCounter();

	[Plug("Mosa.Kernel.BareMetal.Platform::InitializeFallbackPerformanceTimer")]
	public static bool InitializeFallbackPerformanceTimer() => PitPerformanceTimer.Initialize();

	[Plug("Mosa.Kernel.BareMetal.Platform::IsQemuMicrovmLegacyTimerProfile")]
	public static bool IsQemuMicrovmLegacyTimerProfile() => QemuFirmwareConfiguration.TryGetMicrovmLegacyTimerProfile(out var supported) && supported;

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

	[NoSafePoint]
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

		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::PrepareFaultHandler")]
		public static void PrepareFaultHandler() => PageTable.PrepareFaultHandler();

		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::FindAvailableVirtualPage")]
		public static ulong FindAvailableVirtualPage(ulong startPage, uint count, ulong maximumPage) => PageTable.FindAvailableVirtualPage(startPage, count, maximumPage);

		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::MapVirtualAddressToPhysical")]
		public static void MapVirtualAddressToPhysical(Pointer virtualAddress, Pointer physicalAddress, bool present = true) => PageTable.MapVirtualAddressToPhysical(virtualAddress, physicalAddress, present);

		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::MapDevicePage")]
		public static void MapDevicePage(Pointer virtualAddress, Pointer physicalAddress) => PageTable.MapDevicePage(virtualAddress, physicalAddress);

		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::SetPageAccessible")]
		public static bool SetPageAccessible(Pointer virtualAddress, bool accessible) => PageTable.SetPageAccessible(virtualAddress, accessible);

		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::TryGetPhysicalAliases")]
		public static bool TryGetPhysicalAliases(Pointer physicalAddress, ulong[] addresses, out int count) => PageTable.TryGetPhysicalAliases(physicalAddress, addresses, out count);

		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::SetGCPollPagePresent")]
		public static bool SetGCPollPagePresent(bool present) => PageTable.SetGCPollPagePresent(present);

		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::GetTlbShootdownCounters")]
		public static TlbShootdownCounters GetTlbShootdownCounters() => TlbShootdown.Counters;

		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::GetPhysicalAddressFromVirtual")]
		public static Pointer GetPhysicalAddressFromVirtual(Pointer virtualAddress) => PageTable.GetPhysicalAddressFromVirtual(virtualAddress);
	}

	[NoSafePoint]
	public static class InterruptPlug
	{
		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::Initialize")]
		public static void Initialize() => IDT.Setup();

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::BroadcastFixedVector")]
		public static void BroadcastFixedVector(uint vector) => LocalAPIC.BroadcastFixedVector((byte)vector);

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::SetHandler")]
		public static void SetHandler(InterruptHandler handler) => IDT.SetInterruptHandler(handler);

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::SupportsDeferredDispatch")]
		public static bool SupportsDeferredDispatch() => true;

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::GetDeviceIRQ")]
		public static int GetDeviceIRQ(uint interrupt) => IoApicInterrupts.IsActive
			? IoApicInterrupts.GetRouteForVector(interrupt)
			: interrupt is >= 0x20 and < 0x30 ? (int)(interrupt - 0x20) : -1;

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

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::SaveAndDisable")]
		public static uint SaveAndDisable() => InterruptState.SaveAndDisable();

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::Restore")]
		public static void Restore(uint state) => InterruptState.Restore(state);

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::ServicePendingShootdown")]
		public static void ServicePendingShootdown() => TlbShootdown.ServicePending();

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::MemoryBarrier")]
		public static void MemoryBarrier()
		{
			var barrier = 0;
			System.Threading.Interlocked.Exchange(ref barrier, 0);
		}
	}

	[NoSafePoint]
	public static class IOPlug
	{
		[Plug("Mosa.Kernel.BareMetal.Platform+IO::In8")]
		public static byte In8(ushort address) => Native.In8(address);

		[Plug("Mosa.Kernel.BareMetal.Platform+IO::In16")]
		public static ushort In16(ushort address) => Native.In16(address);

		[Plug("Mosa.Kernel.BareMetal.Platform+IO::In32")]
		public static uint In32(ushort address) => Native.In32(address);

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
		public static int GetProcessorSlotCount()
		{
			if (!BootSettings.EnableSecondaryProcessors)
				return 1;

			var count = ProcessorTopology.OnlineProcessorCount;
			return count > 0 && count < 256 ? count : 256;
		}

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SupportsMonitorOwnershipAccounting")]
		public static bool SupportsMonitorOwnershipAccounting() => true;

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::GetProcessorIndex")]
		public static int GetProcessorIndex() => ProcessorTopology.GetCurrentSchedulerSlot();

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
		public static bool WakeProcessor(int processor)
		{
			for (var index = 0; index < ProcessorTopology.Count; index++)
			{
				var id = ProcessorTopology.GetApicId(index);
				var slot = id == ProcessorTopology.BootstrapApicId ? 0 : ProcessorTopology.GetSchedulerSlot(index);
				if (id != ProcessorTopology.BootstrapApicId && slot == 0)
					continue;
				if (slot == processor && ProcessorTopology.IsEnabled(index) && !ProcessorTopology.IsX2Apic(index) && id < byte.MaxValue)
					return LocalAPIC.TrySendReschedule((byte)id);
			}
			return false;
		}

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SignalTermination")]
		public static void SignalTermination() => Scheduler.SignalTermination();

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SignalSystemCall")]
		public static object SignalSystemCall() => Scheduler.SignalSystemCall();

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SwitchToThread")]
		public static void SwitchToThread(Thread thread) => Scheduler.SwitchToThread(thread);

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SetupThreadStack")]
		public static Pointer SetupThreadStack(Pointer stackTop, Pointer methodAddress, Pointer termAddress) => Scheduler.SetupThreadStack(stackTop, methodAddress, termAddress);

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SetReturnObject")]
		public static void SetReturnObject(Pointer stackTop, Pointer ob) => Scheduler.SetReturnObject(stackTop, ob);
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
