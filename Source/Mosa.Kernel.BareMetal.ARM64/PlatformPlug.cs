// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Misc;
using Mosa.Runtime;
using Mosa.Runtime.ARM64;
using Mosa.Runtime.Plug;

namespace Mosa.Kernel.BareMetal.ARM64;

public static class PlatformPlug
{
	public static void ForceInclude()
	{ }

	[Plug("Mosa.Kernel.BareMetal.Platform::Initialize")]
	public static void Initialize()
	{
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::GetBootReservedRegion")]
	public static AddressRange GetBootReservedRegion()
	{
		if (LimineBootState.BootSize == 0)
		{
			Debug.WriteLine("M1 E memory boot-region.uninitialized arch=arm64");
			Debug.Fatal();
		}

		return new AddressRange(LimineBootState.BootAddress, LimineBootState.BootSize);
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::GetInitialGCMemoryPool")]
	public static AddressRange GetInitialGCMemoryPool()
	{
		if (LimineBootState.HeapSize == 0)
		{
			Debug.WriteLine("M1 E memory heap-region.uninitialized arch=arm64");
			Debug.Fatal();
		}

		return new AddressRange(LimineBootState.HeapAddress, LimineBootState.HeapSize);
	}

	[NoSafePoint]
	[Plug("Mosa.Kernel.BareMetal.Platform::GetVirtualAddressFromPhysical")]
	public static Pointer GetVirtualAddressFromPhysical(Pointer address)
	{
		if (!LimineBootState.TryTranslate(address.ToUInt64(), out var mapped))
		{
			Debug.WriteLine("M1 E memory direct-map.invalid arch=arm64");
			Debug.Fatal();
		}

		return new Pointer(mapped);
	}

	[Plug("Mosa.Kernel.BareMetal.Platform::GetPlatformArchitecture")]
	public static PlatformArchitecture GetPlatformArchitecture() => PlatformArchitecture.ARM64;

	[Plug("Mosa.Kernel.BareMetal.Platform::GetBootFramebufferResponse")]
	public static Pointer GetBootFramebufferResponse() => SecondaryProcessors.FramebufferResponse;

	[Plug("Mosa.Kernel.BareMetal.Platform::GetImportMemoryMapEntryCount")]
	public static uint GetImportMemoryMapEntryCount() => LimineMemoryMapImporter.GetEntryCount(LimineBootState.MemoryMapResponse);

	[Plug("Mosa.Kernel.BareMetal.Platform::ImportMemoryMap")]
	public static void ImportMemoryMap() => LimineMemoryMapImporter.Import(LimineBootState.MemoryMapResponse);

	[Plug("Mosa.Kernel.BareMetal.Platform::StartSecondaryProcessors")]
	public static void StartSecondaryProcessors() => SecondaryProcessors.Start();

	[Plug("Mosa.Kernel.BareMetal.Platform::DebugWrite")]
	public static void DebugWrite(byte value) => SecondaryProcessors.DebugWrite(value);

	[Plug("Mosa.Kernel.BareMetal.Platform::EnableManagedSecondaryProcessors")]
	public static void EnableManagedSecondaryProcessors() => SecondaryProcessors.EnableManagedSecondaryProcessors();

	[Plug("Mosa.Kernel.BareMetal.Platform::GetProcessorCount")]
	public static int GetProcessorCount() => SecondaryProcessors.ProcessorCount;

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

	//[Plug("Mosa.Kernel.BareMetal.Platform::ConsoleWrite")]
	//public static void ConsoleWrite(byte c) => ARM32.VGAConsole.Write(c);

	//[Plug("Mosa.Kernel.BareMetal.Platform::DebugWrite")]
	//public static void DebugWrite(byte c) => ARM32.SerialDebug.Write(c);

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

		[NoSafePoint]
		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::MapVirtualAddressToPhysical")]
		public static void MapVirtualAddressToPhysical(Pointer virtualAddress, Pointer physicalAddress, bool present = true)
		{
			Debug.WriteLine("M1 E memory page-mapping.unsupported arch=arm64");
			Debug.Fatal();
		}

		[NoSafePoint]
		[Plug("Mosa.Kernel.BareMetal.Platform+PageTable::GetPhysicalAddressFromVirtual")]
		public static Pointer GetPhysicalAddressFromVirtual(Pointer virtualAddress)
		{
			Debug.WriteLine("M1 E memory address-translation.unsupported arch=arm64");
			Debug.Fatal();
			return Pointer.Zero;
		}
	}

	[NoSafePoint]
	public static class InterruptPlug
	{
		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::Initialize")]
		public static void Initialize() => InterruptController.Initialize();

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::SetHandler")]
		public static void SetHandler(InterruptHandler interruptHandler) => InterruptController.SetHandler(interruptHandler);

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::SupportsDeferredDispatch")]
		public static bool SupportsDeferredDispatch() => true;

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::GetDeviceIRQ")]
		public static int GetDeviceIRQ(uint interrupt) => InterruptController.GetDeviceIRQ(interrupt);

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

	[NoSafePoint]
	public static class SchedulerPlug
	{
		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SupportsMonitorOwnershipAccounting")]
		public static bool SupportsMonitorOwnershipAccounting() => true;

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::GetProcessorSlotCount")]
		public static int GetProcessorSlotCount() => SecondaryProcessors.ProcessorCount;

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::GetProcessorIndex")]
		public static int GetProcessorIndex() => SecondaryProcessors.GetProcessorIndex();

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
		public static void SwitchToThread(Thread thread) => Native.SwitchContext(thread.StackStatePointer.ToInt64());

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SetupThreadStack")]
		public static Pointer SetupThreadStack(Pointer stackTop, Pointer methodAddress, Pointer termAddress)
		{
			var frame = stackTop - 320;
			for (var offset = 0u; offset < 320; offset += 8)
				frame.Store64(offset, 0);

			frame.Store64(240, termAddress.ToUInt64());
			frame.Store64(248, 4UL);
			frame.Store64(256, stackTop.ToUInt64());
			frame.Store64(280, methodAddress.ToUInt64());
			frame.Store64(288, 5UL);
			return frame;
		}

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::SetReturnObject")]
		public static void SetReturnObject(Pointer stackTop, Pointer value) => (stackTop - 320).Store64(0, value.ToUInt64());
	}

	public static class SerialPlug
	{
		//public static void Setup(int serial) => ARM32.Serial.Setup((ushort)serial);

		//public static void Write(int serial, byte data) => ARM32.Serial.Write((ushort)serial, data);

		//public static byte Read(int serial) => ARM32.Serial.Read((ushort)serial);

		//public static bool IsDataReady(int serial) => ARM32.Serial.IsDataReady((ushort)serial);
	}
}
