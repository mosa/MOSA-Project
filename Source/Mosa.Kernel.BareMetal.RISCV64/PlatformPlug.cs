// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Misc;
using Mosa.Kernel.BareMetal.BootMemory;
using Mosa.Runtime;
using Mosa.Runtime.Plug;
using Mosa.Runtime.RISCV64;

namespace Mosa.Kernel.BareMetal.RISCV64;

/// <summary>
/// Initial QEMU virt platform contract. RAM is identity mapped and only the boot
/// hart is used. Interrupt and scheduler services remain explicitly unsupported.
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

	public static class InterruptPlug
	{
		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::Initialize")]
		public static void Initialize()
		{ }

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::Enable")]
		public static void Enable()
		{
			// The initial RISC-V platform is polling-only. Keep interrupts disabled
			// until trap entry, routing, and scheduler support are implemented.
		}

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::Disable")]
		public static void Disable()
		{ }

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::SaveAndDisable")]
		public static uint SaveAndDisable() => 0;

		[Plug("Mosa.Kernel.BareMetal.Platform+Interrupt::Restore")]
		public static void Restore(uint state)
		{ }
	}

	public static class SchedulerPlug
	{
		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::Start")]
		public static void Start() => throw new System.NotSupportedException("RISC-V scheduler context switching is not implemented.");

		[Plug("Mosa.Kernel.BareMetal.Platform+Scheduler::Yield")]
		public static void Yield()
		{ }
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
