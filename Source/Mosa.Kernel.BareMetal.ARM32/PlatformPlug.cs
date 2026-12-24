// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Misc;
using Mosa.Runtime;
using Mosa.Runtime.Plug;

namespace Mosa.Kernel.BareMetal.ARM32;

public static class PlatformPlug
{
	private const uint BootReservedAddress = 0x02FF0000; // 16 pages immediately before the initial GC pool
	private const uint BootReservedSize = 16 * 4096;
	private const uint PhysicalMemorySize = 1024 * 1024 * 1024;
	private const uint InitialGCMemoryPoolAddress = 0x03000000;  // @ 48MB
	private const uint InitialGCMemoryPoolSize = 16 * 1024 * 1024 - 0x2000;  // [Size=16MB minus framebuffer workspace]

	public static void ForceInclude()
	{ }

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

	[Plug("Mosa.Kernel.BareMetal.Platform::Setup")]
	public static void Setup(Pointer stackFrame)
	{
		Multiboot.Setup(Pointer.Zero, 0);
		SystemBoard.Setup();
		MMIO.Setup();
		SerialController.Setup();
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::Initialize")]
	public static void Initialize() => ARM32VideoCoreFramebuffer.Initialize();

	[Plug("Mosa.Kernel.BareMetal.Platform::GetBootFramebufferResponse")]
	public static Pointer GetBootFramebufferResponse() => ARM32VideoCoreFramebuffer.Response;

	[Plug("Mosa.Kernel.BareMetal.Platform::GetBootFramebufferRange")]
	public static AddressRange GetBootFramebufferRange() => ARM32VideoCoreFramebuffer.MemoryRange;

	[Plug("Mosa.Kernel.BareMetal.Platform::GetBootFramebufferWorkspaceRange")]
	public static AddressRange GetBootFramebufferWorkspaceRange() => ARM32VideoCoreFramebuffer.WorkspaceRange;

	[Plug("Mosa.Kernel.BareMetal.Platform::StartSecondaryProcessors")]
	public static void StartSecondaryProcessors() => ARM32SecondaryProcessors.Start();

	[Plug("Mosa.Kernel.BareMetal.Platform::GetProcessorCount")]
	public static int GetProcessorCount() => ARM32SecondaryProcessors.StartedProcessorCount;

	[Plug("Mosa.Kernel.BareMetal.Platform::GetBootReservedRegion")]
	public static AddressRange GetBootReservedRegion() => new AddressRange(BootReservedAddress, BootReservedSize);

	[Plug("Mosa.Kernel.BareMetal.Platform::GetAvailableMemoryRange")]
	public static AddressRange GetAvailableMemoryRange() => new AddressRange(0u, PhysicalMemorySize);

	[Plug("Mosa.Kernel.BareMetal.Platform::GetInitialGCMemoryPool")]
	public static AddressRange GetInitialGCMemoryPool() => new AddressRange(InitialGCMemoryPoolAddress, InitialGCMemoryPoolSize);

	[Plug("Mosa.Kernel.BareMetal.Platform::GetPlatformArchitecture")]
	public static PlatformArchitecture GetPlatformArchitecture() => PlatformArchitecture.ARM32;

	[Plug("Mosa.Kernel.BareMetal.Platform::ConsoleWrite")]
	public static void ConsoleWrite(byte c) => SerialController.Write(c);

	[Plug("Mosa.Kernel.BareMetal.Platform::IsDebugOutputAvailable")]
	public static bool IsDebugOutputAvailable() => true;

	[Plug("Mosa.Kernel.BareMetal.Platform::DebugWrite")]
	public static void DebugWrite(byte c) => SerialController.Write(c);

	public static class PageTablePlug
	{
		//[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::Setup")]
		//public static void Setup() => ARM32.PageTable.Setup();

		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::GetPageShift")]
		public static uint GetPageShift() => 12;

		//[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::Initialize")]
		//public static void Initialize() => ARM32.PageTable.Initialize();

		//[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::Enable")]
		//public static void Enable() => ARM32.PageTable.Enable();

		//[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::MapVirtualAddressToPhysical")]
		//public static void MapVirtualAddressToPhysical(Pointer virtualAddress, Pointer physicalAddress, bool present = true) => ARM32.PageTable.MapVirtualAddressToPhysical(virtualAddress, physicalAddress, present);

		//[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::GetPhysicalAddressFromVirtual")]
		//public static Pointer GetPhysicalAddressFromVirtual(Pointer virtualAddress) => ARM32.PageTable.GetPhysicalAddressFromVirtual(virtualAddress);
	}

	public static class InterruptPlug
	{
		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::Setup")]
		public static void Setup() => ARM32InterruptController.Setup();

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::SetHandler")]
		public static void SetHandler(InterruptHandler handler) => ARM32InterruptController.SetHandler(handler);

		[NoSafePoint]
		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::GetDeviceIRQ")]
		public static int GetDeviceIRQ(uint interrupt) => interrupt < 32 ? (int)interrupt : -1;

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::Enable")]
		public static void Enable() => ARM32InterruptController.EnableInterrupts();

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::Disable")]
		public static void Disable() => ARM32InterruptController.DisableInterrupts();

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::SaveAndDisable")]
		public static uint SaveAndDisable() => ARM32InterruptController.SaveAndDisableInterrupts();

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::Restore")]
		public static void Restore(uint state) => ARM32InterruptController.RestoreInterrupts(state);

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::EnableIRQ")]
		public static void EnableIRQ(byte irq) => ARM32InterruptController.EnableIRQ(irq);

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::DisableIRQ")]
		public static void DisableIRQ(byte irq) => ARM32InterruptController.DisableIRQ(irq);
	}

	public static class IOPlugPlug
	{
		[Plug("Mosa.Kernel.BareMetal.Platform+IO::In8")]
		public static byte In8(ushort address) => new Pointer(address).Load8();

		[Plug("Mosa.Kernel.BareMetal.Platform+IO::In16")]
		public static ushort In16(ushort address) => new Pointer(address).Load16();

		[Plug("Mosa.Kernel.BareMetal.Platform+IO::In32")]
		public static uint In32(ushort address) => new Pointer(address).Load32();

		[Plug("Mosa.Kernel.BareMetal.Platform+IO::Out8")]
		public static void Out8(ushort address, byte data) => new Pointer(address).Store8(data);

		[Plug("Mosa.Kernel.BareMetal.Platform+IO::Out16")]
		public static void Out16(ushort address, ushort data) => new Pointer(address).Store16(data);

		[Plug("Mosa.Kernel.BareMetal.Platform+IO::Out32")]
		public static void Out32(ushort address, uint data) => new Pointer(address).Store32(data);
	}

	public static class SchedulerPlug
	{
		//[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::Start")]
		//public static void Start() => ARM32.Scheduler.Start();

		//[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::Yield")]
		//public static void Yield() => ARM32.Scheduler.Yield();

		//[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SignalTermination")]
		//public static void SignalTermination() => ARM32.Scheduler.SignalTermination();

		//[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SwitchToThread")]
		//public static void SwitchToThread(Thread thread) => ARM32.Scheduler.SwitchToThread(thread);

		//[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SetupThreadStack")]
		//public static Pointer SetupThreadStack(Pointer stackTop, Pointer methodAddress, Pointer termAddress) => ARM32.Scheduler.SetupThreadStack(stackTop, methodAddress, termAddress);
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
