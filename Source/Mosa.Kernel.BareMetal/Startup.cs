// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceDriver;
using Mosa.DeviceDriver.ISA;
using Mosa.DeviceDriver.ScanCodeMap;
using Mosa.DeviceDriver.VirtIO;
using Mosa.DeviceSystem.Disks;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Framework.MMIO;
using Mosa.DeviceSystem.Keyboard;
using Mosa.DeviceSystem.Misc;
using Mosa.DeviceSystem.Services;
using Mosa.FileSystem.FAT;
using Mosa.Kernel.BareMetal.Benchmark;
using Mosa.Kernel.BareMetal.BootMemory;
using Mosa.Runtime;
using Mosa.Runtime.Plug;

namespace Mosa.Kernel.BareMetal;

public static class Startup
{
	[Plug("Mosa.Runtime.StartUp::InitializePlatform")]
	public static void Initialize(Pointer stackFrame)
	{
		Platform.Interrupt.Disable();
		Platform.Setup(stackFrame);
		InitialGCMemory.Initialize();
		BootOptions.Setup();
		Debug.Setup();
		BootStatus.Initalize();

		if (BootOptions.IsValue("ui", "gui"))
			ScreenConsole.StartBootCapture(32768, Debug.IsEnabled && Platform.GetPlatformArchitecture() == PlatformArchitecture.X64);

		Debug.WriteLineM1("D", "boot", "initialize.begin");
		if (BootOptions.IsValue("startup-diagnostics", "1"))
			Platform.ReportStartupCpuFeatures();
		Debug.WriteLineM1Hex("I", "boot", "initial_stack", "address", stackFrame.ToUInt64());
		ReportBootResolution();
		ReportBootFramebufferModes();

		Console.BackgroundColor = ConsoleColor.Black;
		Console.ForegroundColor = ConsoleColor.Yellow;
		Console.Clear();

		Console.WriteLine("MOSA BareMetal v2.6");

		Console.WriteLine();

		Console.WriteLine("Initializing kernel...");

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Initial garbage collection...");
		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Platform initialization...");
		Platform.Initialize();
		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");

		Debug.WriteLineM1("D", "boot", "initialize.complete");
	}

	private static void ReportBootResolution()
	{
		if (!Debug.IsEnabled)
			return;

		ulong width = 0;
		ulong height = 0;
		if (Multiboot.V2.TryGetTag(8, out var tag, out var length) && length >= 22 && tag.Load8(21) <= 1)
		{
			width = tag.Load32(12);
			height = tag.Load32(16);
		}
		else if (Multiboot.V1.TryGetFramebufferResolution(out var v1Width, out var v1Height))
		{
			width = v1Width;
			height = v1Height;
		}
		else
		{
			var response = Platform.GetBootFramebufferResponse();
			if (!response.IsNull && response.Load64(8) != 0)
			{
				var list = response.LoadPointer(16);
				if (!list.IsNull)
				{
					var framebuffer = list.LoadPointer();
					if (!framebuffer.IsNull)
					{
						width = framebuffer.Load64(8);
						height = framebuffer.Load64(16);
					}
				}
			}
		}

		if (width != 0 && height != 0)
			Debug.WriteLineM1("I", "boot", "framebuffer.resolution", "width", width, "height", height);
		else
			Debug.WriteLineM1("I", "boot", "framebuffer.unavailable");
	}

	private static void ReportBootFramebufferModes()
	{
		if (!Debug.IsEnabled)
			return;

		if (!LimineFramebufferModes.TryGetFramebuffers(Platform.GetBootFramebufferResponse(), out var framebuffers, out var framebufferCount))
		{
			Debug.WriteLineM1("I", "boot", "framebuffer.modes_unavailable");
			return;
		}

		for (var framebufferIndex = 0UL; framebufferIndex < framebufferCount; framebufferIndex++)
		{
			if (!LimineFramebufferModes.TryGetModes(framebuffers, framebufferIndex, out var modes, out var modeCount))
			{
				Debug.WriteLineM1("W", "boot", "framebuffer.modes_invalid", "framebuffer", framebufferIndex);
				continue;
			}

			Debug.WriteLineM1("I", "boot", "framebuffer.modes_begin", "framebuffer", framebufferIndex, "count", modeCount);
			for (var modeIndex = 0UL; modeIndex < modeCount; modeIndex++)
			{
				if (!LimineFramebufferModes.TryGetMode(modes, modeIndex, out var width, out var height, out var bpp))
				{
					Debug.WriteLineM1("W", "boot", "framebuffer.mode_invalid", "framebuffer", framebufferIndex, "index", modeIndex);
					continue;
				}

				Debug.Write("M1 I boot framebuffer.mode framebuffer=");
				Debug.Write(framebufferIndex);
				Debug.Write(" index=");
				Debug.Write(modeIndex);
				Debug.Write(" width=");
				Debug.Write(width);
				Debug.Write(" height=");
				Debug.Write(height);
				Debug.Write(" bpp=");
				Debug.Write((ulong)bpp);
				Debug.WriteLine();
			}
		}
	}

	[Plug("Mosa.Runtime.StartUp::KernelEntryPoint")]
	public static void EntryPoint()
	{
		Debug.WriteLineM1("D", "boot", "entrypoint.begin");

		var architecture = Platform.GetPlatformArchitecture();

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Boot page allocator...");
		BootPageAllocator.Setup();
		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Memory map...");
		BootMemoryMap.Setup();
		Platform.ReserveTrampolinePage();
		BootMemoryMap.Dump();
		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");

		if (Platform.SupportsEarlyPCIDiagnostics() && BootOptions.IsValue("early-pci", "1"))
			EarlyPciDiagnostic.Run();

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Physical page allocator...");
		PageFrameAllocator.Setup();
		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Page table...");
		PageTable.Setup();
		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Virtual page allocator...");
		VirtualPageAllocator.Setup();
		Platform.PageTable.PrepareFaultHandler();
		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Interrupt Manager...");
		InterruptManager.Initialize();
		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Secondary processors...");
		Platform.StartSecondaryProcessors();
		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Garbage collection...");
		GCMemory.Setup();
		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Virtual memory allocator...");
		VirtualMemoryAllocator.Setup();
		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Scheduler...");
		Scheduler.Setup();
		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");

		var deferredIrqs = Platform.Interrupt.SupportsDeferredDispatch();
		if (deferredIrqs)
		{
			if (BootOptions.IsValue("deferred-irq-proof", "1") || BootOptions.IsValue("ioapic-proof", "1"))
			{
				DeferredIrqDiagnostics.Initialize(Scheduler.ProcessorSlotCount);
				if (!DeferredIrqDiagnostics.VerifyAllocationCounter())
					Debug.Fatal();
				Debug.WriteLine("deferred_irq.allocation_counter_selftest observed=1");
			}

			Console.ForegroundColor = ConsoleColor.LightGreen;
			Console.Write("> Deferred IRQ worker...");
			InterruptManager.StartDeferredWorker();
			Console.ForegroundColor = ConsoleColor.DarkGray;
			Console.WriteLine(" [Completed]");
		}

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Hardware abstraction layer...");
		var hardware = new HardwareAbstractionLayer();
		var deviceService = new DeviceService();
		HAL.Set(hardware);
		HAL.SetInterruptHandler(deferredIrqs ? deviceService.ProcessDeferredInterrupt : deviceService.ProcessInterrupt);
		HAL.SetInterruptTopHalfHandler(deviceService.ProcessInterruptTopHalf);
		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");
		Debug.WriteLineM1("I", "boot", "hardware_abstraction.ready");

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Setting interrupt handler...");
		if (deferredIrqs)
			InterruptManager.SetDeferredHandler(ProcessInterrupt);

		InterruptManager.SetHandler(ProcessInterruptTopHalf);
		Platform.Interrupt.InitializeRouting();

		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");
		Debug.WriteLineM1("I", "boot", "interrupt_handler.ready");

		ShowStartupScreen();

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Registering device drivers...");
		var wait = new VirtIOIterationWait(hardware.GetProcessorPause());
		if (architecture == Mosa.DeviceSystem.Misc.PlatformArchitecture.X86 ||
			architecture == Mosa.DeviceSystem.Misc.PlatformArchitecture.X64 && BootOptions.IsValue("virtio-dma", "identity"))
			deviceService.RegisterDeviceDriver(Setup.GetAlternatePciDeviceDriverRegistryEntries(hardware, wait, includeGpu: true));
		else
			deviceService.RegisterDeviceDriver(Setup.GetDeviceDriverRegistryEntries());

		IMMIOPlatformInventory mmioInventory = null;
		IMMIODeviceIdentityReader mmioIdentityReader = null;
		if (Multiboot.V1.IsAvailable || Multiboot.Protocol == BootProtocol.Pvh)
		{
			const bool pollingMMIO = true; // Interrupt routing is enabled only after IOAPIC/GSI support is implemented.
			var bootInventory = new BootMMIOPlatformInventory(pollingMMIO);
			mmioInventory = bootInventory;
			mmioIdentityReader = bootInventory;
			deviceService.RegisterDeviceDriver(Setup.GetMMIODeviceDriverRegistryEntries(hardware, wait, BootMMIODeviceRegisterAccess.Instance, pollingMMIO));
		}
		else
		{
			mmioInventory = Platform.GetMMIOPlatformInventory();
			mmioIdentityReader = Platform.GetMMIODeviceIdentityReader();
			var registerAccess = Platform.GetMMIODeviceRegisterAccess();
			if (mmioInventory != null || mmioIdentityReader != null || registerAccess != null)
			{
				if (mmioInventory == null || mmioIdentityReader == null || registerAccess == null)
					throw new InvalidOperationException("Incomplete platform MMIO inventory configuration");
				const bool pollingMMIO = true;
				deviceService.RegisterDeviceDriver(Setup.GetMMIODeviceDriverRegistryEntries(hardware, wait, registerAccess, pollingMMIO));
			}
		}
		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");
		Debug.WriteLineM1("I", "boot", "device_drivers.registered");

		Console.ForegroundColor = ConsoleColor.Yellow;
		Console.WriteLine();
		Console.WriteLine("Initializing services...");
		Debug.WriteLineM1("D", "boot", "services.initialize.begin");

		var supportsPCServices = Platform.SupportsPCServices();

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Service Manager...");
		var serviceManager = new ServiceManager();
		var diskDeviceService = new DiskDeviceService();
		var partitionService = new PartitionService();
		var isaDeviceService = new ISADeviceService();
		var pciDeviceService = new PCIDeviceService();
		var pcService = new PCService();
		var mmioDeviceService = mmioInventory == null ? null : new MMIODeviceService(mmioInventory, mmioIdentityReader);
		Kernel.ServiceManager = serviceManager;
		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");
		Debug.WriteLineM1("I", "boot", "service_manager.ready");

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Device Service...");
		serviceManager.AddService(deviceService);
		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");
		Debug.WriteLineM1("I", "boot", "device_service.ready");

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Disk Device Service...");
		serviceManager.AddService(diskDeviceService);
		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");
		Debug.WriteLineM1("I", "boot", "disk_service.ready");

		if (mmioDeviceService != null)
		{
			Console.ForegroundColor = ConsoleColor.LightGreen;
			Console.Write("> MMIO Device Service...");
			serviceManager.AddService(mmioDeviceService);
			Console.ForegroundColor = ConsoleColor.DarkGray;
			Console.WriteLine(" [Completed]");
		}

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Partition Service...");
		serviceManager.AddService(partitionService);
		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");
		Debug.WriteLineM1("I", "boot", "partition_service.ready");

		if (supportsPCServices)
		{
			Console.ForegroundColor = ConsoleColor.LightGreen;
			Console.Write("> ISA Device Service...");
			serviceManager.AddService(isaDeviceService);
			Console.ForegroundColor = ConsoleColor.DarkGray;
			Console.WriteLine(" [Completed]");
			Debug.WriteLineM1("I", "boot", "isa_service.ready");

			Console.ForegroundColor = ConsoleColor.LightGreen;
			Console.Write("> PCI Device Service...");
			serviceManager.AddService(pciDeviceService);
			Console.ForegroundColor = ConsoleColor.DarkGray;
			Console.WriteLine(" [Completed]");
			Debug.WriteLineM1("I", "boot", "pci_service.ready");

			Console.ForegroundColor = ConsoleColor.LightGreen;
			Console.Write("> PC Service...");
			serviceManager.AddService(pcService);
			Console.ForegroundColor = ConsoleColor.DarkGray;
			Console.WriteLine(" [Completed]");
			Debug.WriteLineM1("I", "boot", "pc_service.ready");
		}
		else
		{
			Console.ForegroundColor = ConsoleColor.DarkGray;
			Console.WriteLine("Skipping PC-specific device services.");
			Debug.WriteLineM1("I", "boot", "pc_services.skipped");
		}

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Creating partition devices...");
		partitionService.CreatePartitionDevices();
		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");
		Debug.WriteLineM1("I", "boot", "partition_devices.created");

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Registering partition devices...");
		{
			foreach (var partition in deviceService.GetDevices<IPartitionDevice>())
				FileManager.Register(new FatFileSystem(partition.DeviceDriver as IPartitionDevice));
		}
		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");
		Debug.WriteLineM1("I", "boot", "partition_devices.registered");

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> StandardKeyboard...");
		{
			var nativeKeyboard = deviceService.GetFirstDevice<IKeyboard>(DeviceStatus.Online)?.DeviceDriver as IKeyboard;
			var keyboardDevice = deviceService.GetFirstDevice<IKeyboardDevice>(DeviceStatus.Online);
			var stdKeyboard = keyboardDevice?.DeviceDriver as IKeyboardDevice;
			if (nativeKeyboard == null && stdKeyboard == null)
			{
				if (supportsPCServices)
				{
					Console.ForegroundColor = ConsoleColor.Red;
					Console.WriteLine(" [FAIL]");
					Console.WriteLine("No keyboard detected!");
					Debug.WriteLineM1("E", "boot", "keyboard.missing");

					for (; ; )
						HAL.Yield();
				}

				Console.ForegroundColor = ConsoleColor.DarkGray;
				Console.WriteLine(" [Unavailable]");
				Debug.WriteLineM1("W", "boot", "keyboard.unavailable");
			}
			else
			{
				Kernel.Keyboard = nativeKeyboard ?? new Keyboard(stdKeyboard, new US());
				Console.ForegroundColor = ConsoleColor.DarkGray;
				Console.WriteLine(" [Completed]");
				Debug.WriteLineM1("I", "boot", "keyboard.ready");
			}
		}

		if (Platform.GetPerformanceCounterFrequency() == 0 && BootOptions.IsValue("microvm-legacy-timer", "1") && !BootSettings.EnableSecondaryProcessors && !Platform.InitializeFallbackPerformanceTimer())
		{
			Debug.WriteLineM1("E", "clock", "fallback_timer_unavailable");
			Debug.Fatal();
		}

		if (Debug.IsEnabled && Platform.IsDebugOutputAvailable())
			BenchmarkBoot.Run(true, Platform.GetPerformanceCounterFrequency(), Platform.GetPerformanceCounterMask(), ReadPerformanceCounter, Debug.WriteLine);

		Console.ForegroundColor = ConsoleColor.LightGreen;
		Console.Write("> Enabling interrupts...");
		Platform.Interrupt.Enable();
		Console.ForegroundColor = ConsoleColor.DarkGray;
		Console.WriteLine(" [Completed]");
		Debug.WriteLineM1("I", "boot", "interrupts.enabled");

		Debug.WriteLineM1("D", "boot", "entrypoint.complete");
	}

	// Applications may plug this hook once managed allocation and framebuffer access are available.
	public static void ShowStartupScreen()
	{ }

	private static uint ReadPerformanceCounter() => Platform.ReadPerformanceCounter();

	[Plug("Mosa.Runtime.GC::AllocateMemory")]
	private static Pointer AllocateMemory(uint size)
	{
		DeferredIrqDiagnostics.RecordAllocation();

		// Every block is a multiple of the heap alignment so that GCObject.GetHeapSize matches the allocation
		size = GC.GCObject.AlignSize(size);

		return BootStatus.IsGCEnabled
			? GCMemory.AllocateMemory(size)
			: InitialGCMemory.AllocateMemory(size);
	}

	[Mosa.Runtime.NoSafePoint]
	private static void ProcessInterruptTopHalf(uint interrupt, uint errorCode)
	{
		var irq = Platform.Interrupt.GetDeviceIRQ(interrupt);
		if (irq >= 0 && irq < DeviceService.MaxInterrupts)
		{
			var claimed = HAL.ProcessInterruptTopHalf((byte)irq);
			if (interrupt != 32 && Platform.Interrupt.IsIoApicVector(interrupt))
				DeferredIrqDiagnostics.RecordIoApicClaim(interrupt, claimed);
		}
	}

	private static void ProcessInterrupt(uint interrupt, uint errorCode)
	{
		var irq = Platform.Interrupt.GetDeviceIRQ(interrupt);
		if (irq >= 0 && irq < DeviceService.MaxInterrupts)
			HAL.ProcessInterrupt((byte)irq);
	}
}
