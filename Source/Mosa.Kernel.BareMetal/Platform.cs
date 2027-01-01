// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceSystem.Framework.MMIO;
using Mosa.DeviceSystem.Misc;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal;

public static class Platform
{
	// These methods will be plugged and implemented elsewhere in the platform specific implementation

	public static void Setup(Pointer stackFrame)
	{ }

	public static void Initialize()
	{ }

	public static void ReportStartupCpuFeatures()
	{ }

	public static AddressRange GetBootReservedRegion() => new(0, 0);

	public static AddressRange GetAvailableMemoryRange() => new(0, 0);

	public static AddressRange GetInitialGCMemoryPool() => new(0, 0);

	public static bool IsBootMemoryRangeAvailable(Pointer address, ulong size) => false;

	public static Pointer GetVirtualAddressFromPhysical(Pointer address) => address;

	public static Pointer GetBootFramebufferResponse() => Pointer.Zero;

	public static AddressRange GetBootFramebufferRange() => new(0, 0);

	public static AddressRange GetBootFramebufferWorkspaceRange() => new(0, 0);

	public static LinearFramebufferInfo GetLinearFramebuffer() => default;

	public static void ImportMemoryMap()
	{ }

	public static uint GetImportMemoryMapEntryCount() => 0;

	public static void ReserveTrampolinePage()
	{ }

	public static void StartSecondaryProcessors()
	{ }

	public static void EnableManagedSecondaryProcessors()
	{ }

	public static int GetProcessorCount() => 1;

	public static bool IsPageFrameReleaseProtected(Pointer address, uint count) => false;

	public static bool IsDirectMapRangeWritable(Pointer address, uint size) => false;

	public static bool IsDeviceMappingRangeAllowed(ulong address, ulong size) => false;

	public static IMMIOPlatformInventory GetMMIOPlatformInventory() => null;

	public static IMMIODeviceIdentityReader GetMMIODeviceIdentityReader() => null;

	public static IVirtIODeviceRegisterAccess GetMMIODeviceRegisterAccess() => null;

	public static void Pause() => throw new System.NotSupportedException("Processor pause is not supported by this platform");

	public static PlatformArchitecture GetPlatformArchitecture() => PlatformArchitecture.None;

	public static bool SupportsPCServices() => false;

	public static bool TryShutdown()
	{
		var pc = Kernel.ServiceManager.GetFirstService<Mosa.DeviceSystem.Services.PCService>();

		return pc != null && pc.Shutdown();
	}

	public static bool SupportsEarlyPCIDiagnostics() => false;

	public static void ConsoleWrite(byte c)
	{ }

	public static bool IsDebugOutputAvailable() => false;

	public static void DebugWrite(byte c)
	{ }

	public static Time GetTime() => TryGetTime(out var time) ? time : default;

	public static bool TryGetTime(out Time time)
	{
		time = default;
		return false;
	}

	/// <summary>Gets tenths of a second since the early-kernel boot clock was initialized.</summary>
	public static bool TryGetUptime(out ulong tenths)
	{
		tenths = 0;
		return false;
	}

	public static uint GetPerformanceCounterFrequency() => 0;

	public static uint GetPerformanceCounterMask() => 0;

	public static uint ReadPerformanceCounter() => 0;

	public static bool InitializeFallbackPerformanceTimer() => false;

	public static bool IsQemuMicrovmLegacyTimerProfile() => false;

	public static class PageTable
	{
		public static uint GetPageShift() => 0;

		public static void Setup()
		{ }

		public static void Initialize()
		{ }

		public static void Enable()
		{ }

		public static void PrepareFaultHandler()
		{ }

		public static ulong FindAvailableVirtualPage(ulong startPage, uint count, ulong maximumPage) => startPage;

		public static void MapVirtualAddressToPhysical(Pointer virtualAddress, Pointer physicalAddress, bool present = true)
		{ }

		public static void MapDevicePage(Pointer virtualAddress, Pointer physicalAddress)
			=> throw new System.NotSupportedException("Uncached device-page mapping is not supported by this platform");

		public static bool SetPageAccessible(Pointer virtualAddress, bool accessible) => false;

		public static bool TryGetPhysicalAliases(Pointer physicalAddress, ulong[] addresses, out int count)
		{
			count = 0;
			return false;
		}

		public static bool SetGCPollPagePresent(bool present) => false;

		public static TlbShootdownCounters GetTlbShootdownCounters() => null;

		public static Pointer GetPhysicalAddressFromVirtual(Pointer virtualAddress) => Pointer.Zero;
	}

	public static class Interrupt
	{
		public static void BroadcastFixedVector(uint vector)
		{ }

		public static void Initialize()
		{ }

		public static void SetHandler(InterruptHandler handler)
		{ }

		public static void InitializeRouting()
		{ }

		public static bool SupportsDeferredDispatch() => false;

		[NoSafePoint]
		public static bool IsIoApicVector(uint interrupt) => false;

		public static bool TryTargetIRQ(uint globalInterrupt, int processorSlot) => false;

		public static bool TryMaskIRQ(uint globalInterrupt, bool masked) => false;

		public static int GetIRQVector(uint globalInterrupt) => -1;

		[NoSafePoint]
		public static int GetDeviceIRQ(uint interrupt) => -1;

		public static int ResolveDeviceIRQ(uint interrupt, bool isa) => interrupt < 32 ? (int)interrupt : -1;

		public static bool ConfigureDeviceIRQ(byte route, bool activeLow, bool levelTriggered, bool firstHandler) => true;

		public static void Enable()
		{ }

		public static void Disable()
		{ }

		public static void EnableIRQ(byte irq)
		{ }

		public static void DisableIRQ(byte irq)
		{ }

		public static uint SaveAndDisable() => 0;

		public static void Restore(uint state)
		{ }

		public static void ServicePendingShootdown()
		{ }

		public static void MemoryBarrier() => throw new System.NotSupportedException("Memory barriers are not supported by this platform");
	}

	public static class IO
	{
		public static byte In8(ushort address) => 0;

		public static ushort In16(ushort address) => 0;

		public static uint In32(ushort address) => 0;

		[NoSafePoint]
		public static void Out8(ushort address, byte data)
		{ }

		public static void Out16(ushort address, ushort data)
		{ }

		public static void Out32(ushort address, uint data)
		{ }
	}

	public static class Scheduler
	{
		public static bool SupportsMonitorOwnershipAccounting() => false;

		public static int GetProcessorSlotCount() => 1;

		public static int GetProcessorIndex() => 0;

		public static void Start()
		{ }

		public static void Yield()
		{ }

		public static void Idle() => Yield();

		public static bool SupportsIdleWakeup() => false;

		public static void EnableInterruptsAndHalt() => throw new System.NotSupportedException("Atomic idle is not supported by this platform");

		public static bool WakeProcessor(int processor) => false;

		public static void SignalTermination()
		{ }

		public static object SignalSystemCall() => null;

		public static void SwitchToThread(Thread thread)
		{ }

		public static Pointer SetupThreadStack(Pointer stackTop, Pointer methodAddress, Pointer termAddress) => Pointer.Zero;

		public static void SetupThreadTarget(Pointer stackTop, Pointer target) { }

		public static void SetReturnObject(Pointer stackTop, Pointer ob)
		{ }
	}

	public static class Serial
	{
		public static void Setup(int serial)
		{ }

		public static void Write(int serial, byte data)
		{ }

		public static byte Read(int serial) => 0;

		public static bool IsDataReady(int serial) => false;
	}
}
