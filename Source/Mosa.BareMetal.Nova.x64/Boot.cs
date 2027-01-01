// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;
using Mosa.Kernel.BareMetal;
using Mosa.Kernel.BareMetal.x64;
using Mosa.Runtime.x64;

namespace Mosa.BareMetal.Nova.x64;

public static class Boot
{
	public static void Main()
	{
		Debug.WriteLineM1("I", "boot", "kernel.entry", "arch", "x64");
		if (BootOptions.IsValue("startup-diagnostics", "1"))
		{
			var maxLeaf = Native.CpuIdRAX(0, 0);
			var maxExtendedLeaf = Native.CpuIdRAX(0x80000000, 0);
			ReportCpuIdentity(maxLeaf, maxExtendedLeaf);

			if (maxLeaf >= 0xB)
			{
				for (ulong level = 0; level < 32; level++)
				{
					var count = Native.CpuIdRBX(0xB, level) & 0xFFFF;
					var type = (Native.CpuIdRCX(0xB, level) >> 8) & 0xFF;
					if (count == 0 || type == 0)
						break;

					Debug.WriteLineM1("I", "cpu", "hardware.topology_level", "type", type, "logical_processors", count);
				}
			}
		}

		Mosa.Kernel.BareMetal.Scheduler.CreateThread(Program.EntryPoint, "Nova Desktop");
		if (BootOptions.IsValue("x64-smp-test", "1"))
			SmpValidation.Setup();
		Native.Cli();
		Native.Out8(0x21, (byte)(Native.In8(0x21) & 0xF8));
		Native.Out8(0xA1, (byte)(Native.In8(0xA1) & 0xEF));
		Mosa.Kernel.BareMetal.Scheduler.Start();
		Debug.WriteLineM1("E", "scheduler", "stopped", "arch", "x64");
		Debug.Fatal();
	}

	private static void ReportCpuIdentity(ulong maximumLeaf, ulong maximumExtendedLeaf)
	{
		var vendor = new StringBuilder(12);
		AppendCpuVendorRegister(vendor, Native.CpuIdRBX(0, 0));
		AppendCpuVendorRegister(vendor, Native.CpuIdRDX(0, 0));
		AppendCpuVendorRegister(vendor, Native.CpuIdRCX(0, 0));
		Debug.WriteLineM1("I", "cpu", "identity.vendor", "value", vendor.ToString());
		Debug.WriteLineM1("I", "cpu", "identity.max_leaves", "basic", maximumLeaf, "extended", maximumExtendedLeaf);

		if (maximumLeaf >= 1)
		{
			var signature = (uint)Native.CpuIdRAX(1, 0);
			var baseFamily = (signature >> 8) & 0xF;
			var baseModel = (signature >> 4) & 0xF;
			var extendedFamily = (signature >> 20) & 0xFF;
			var extendedModel = (signature >> 16) & 0xF;
			var family = baseFamily == 0xF ? baseFamily + extendedFamily : baseFamily;
			var model = baseFamily is 0x6 or 0xF ? (extendedModel << 4) | baseModel : baseModel;
			var leaf1Ebx = Native.CpuIdRBX(1, 0);
			Debug.WriteLineM1("I", "cpu", "identity.signature", "value", (ulong)signature);
			Debug.WriteLineM1("I", "cpu", "identity.family_model", "family", (ulong)family, "model", (ulong)model);
			Debug.WriteLineM1("I", "cpu", "identity.stepping", "value", (ulong)(signature & 0xF));
			Debug.WriteLineM1("I", "cpu", "identity.topology", "apic_id", leaf1Ebx >> 24, "logical_processors_per_package", (leaf1Ebx >> 16) & 0xFF);

			var coreCount = 0UL;
			if (vendor.ToString() == "GenuineIntel" && maximumLeaf >= 4)
			{
				var cacheParameters = Native.CpuIdRAX(4, 0);
				if (cacheParameters != 0)
					coreCount = ((cacheParameters >> 26) & 0x3F) + 1;
			}
			else if (maximumExtendedLeaf >= 0x80000008)
				coreCount = (Native.CpuIdRCX(0x80000008, 0) & 0xFF) + 1;

			Debug.WriteLineM1("I", "cpu", "identity.cores", "physical_per_package", coreCount);
		}

		if (maximumExtendedLeaf >= 0x80000004)
		{
			var brand = new StringBuilder(48);
			for (var leaf = 0x80000002UL; leaf <= 0x80000004; leaf++)
			{
				AppendCpuBrandRegister(brand, Native.CpuIdRAX(leaf, 0));
				AppendCpuBrandRegister(brand, Native.CpuIdRBX(leaf, 0));
				AppendCpuBrandRegister(brand, Native.CpuIdRCX(leaf, 0));
				AppendCpuBrandRegister(brand, Native.CpuIdRDX(leaf, 0));
			}

			Debug.WriteLineM1("I", "cpu", "identity.brand", "value", brand.ToString().TrimEnd());
		}

		var leaf1Ecx = maximumLeaf >= 1 ? Native.CpuIdRCX(1, 0) : 0;
		var leaf7Ebx = maximumLeaf >= 7 ? Native.CpuIdRBX(7, 0) : 0;
		Debug.WriteLineM1("I", "cpu", "features.x86", "bmi1", (leaf7Ebx & 8) != 0 ? 1UL : 0UL, "bmi2", (leaf7Ebx & 256) != 0 ? 1UL : 0UL);
		Debug.WriteLineM1("I", "cpu", "features.x86_extended", "sse41", (leaf1Ecx & 0x80000) != 0 ? 1UL : 0UL, "popcnt", (leaf1Ecx & 0x800000) != 0 ? 1UL : 0UL);
	}

	private static void AppendCpuVendorRegister(StringBuilder value, ulong register)
	{
		for (var index = 0; index < 4; index++)
			value.Append((char)(byte)(register >> (index * 8)));
	}

	private static void AppendCpuBrandRegister(StringBuilder value, ulong register)
	{
		for (var index = 0; index < 4; index++)
		{
			var character = (byte)(register >> (index * 8));
			value.Append(character is >= 32 and <= 126 ? (char)character : '?');
		}
	}

	public static void LimineInitialize(ulong request)
	{
		BootOptions.SetupStaticOptions();
		if (Program.UseWindowsDesktop())
			LimineBoot.Initialize(request);
		else
			Initialize(request);
	}

	public static void Initialize(ulong request)
	{
		BootOptions.SetupStaticOptions();
		if (request != 0 && BootOptions.IsValue("virtionetdiag", "1"))
		{
			InitializeVirtIONetworkProbe(request);
			return;
		}

		InitializeSerial();
		SSE.Setup();
		if (request == 0 || !InitializeHeap(request))
			Halt("MOSA X64 ERROR: NO USABLE HEAP\r\n");

		Mosa.Runtime.StartUp.InitializeAssembly();
		Mosa.Runtime.StartUp.InitializeRuntimeMetadata();

		if (!Program.IsValidUserInterface())
			Halt("MOSA X64 ERROR: UNSUPPORTED UI MODE\r\n");

		if (!Program.UseConsole())
			Halt("MOSA X64: DESKTOP NOT IMPLEMENTED\r\n");

		if (!LimineConsole.Initialize(request))
			Halt("MOSA X64 ERROR: UNSUPPORTED FRAMEBUFFER\r\n");

		Shell();
	}

	private static void InitializeVirtIONetworkProbe(ulong request)
	{
		InitializeSerial();
		Native.Cli();
		SSE.Setup();
		if (!LiminePollingHardware.TryCreate(request, 96 * 1024 * 1024, out var pollingHardware, out _, out var memoryError))
			Halt("MOSA X64 ERROR: LIMINE MEMORY " + memoryError + "\r\n");

		Mosa.Runtime.StartUp.InitializeAssembly();
		Mosa.Runtime.StartUp.InitializeRuntimeMetadata();
		BootSettings.EnableDebugOutput = true;
		Debug.Setup();

		if (!LimineConsole.Initialize(request))
			Halt("MOSA X64 ERROR: UNSUPPORTED FRAMEBUFFER\r\n");

		LimineConsole.Write("MOSA X64 VIRTIO POLLING PROBE\n");
		if (LimineVirtIONetworkProbe.Run(pollingHardware, out var probeError))
			LimineConsole.Write("VIRTIO_X64_PROBE_PASS\n");
		else
			LimineConsole.Write("VIRTIO_X64_PROBE_FAIL: " + probeError + "\n");
		Halt(string.Empty);
	}

	private static void InitializeSerial()
	{
		Native.Out8(0x3f9, 0);
		Native.Out8(0x3fb, 0x80);
		Native.Out8(0x3f8, 1);
		Native.Out8(0x3f9, 0);
		Native.Out8(0x3fb, 3);
		Native.Out8(0x3fa, 0xc7);
		Native.Out8(0x3fc, 3);
	}

	private static bool InitializeHeap(ulong request)
	{
		const ulong size = 64 * 1024 * 1024;
		var memoryMap = Read64(request + 88);
		var directMap = Read64(request + 136);
		if (memoryMap == 0 || directMap == 0)
			return false;

		var count = Read64(memoryMap + 8);
		var entries = Read64(memoryMap + 16);
		var offset = Read64(directMap + 8);
		if (entries == 0 || offset == 0)
			return false;

		for (var index = 0UL; index < count; index++)
		{
			var entry = Read64(entries + index * 8);
			if (entry == 0 || Read64(entry + 16) != 0)
				continue;

			var start = Read64(entry);
			var length = Read64(entry + 8);
			var mapped = start + offset;
			if (length < size || mapped < offset || mapped + size < mapped)
				continue;

			InitialGCMemory.Initialize(new AddressRange(mapped, size));
			return true;
		}
		return false;
	}

	private static ulong Read64(ulong address) => Native.Get32(address) | ((ulong)Native.Get32(address + 4) << 32);

	private static void Shell()
	{
		LimineConsole.Write("MOSA Nova x64 console\nType help for commands.\n");
		var buffer = new char[128];
		while (true)
		{
			LimineConsole.Write("> ");
			var length = 0;
			while (true)
			{
				var key = LimineConsole.ReadKey();
				if (key == '\n')
				{
					LimineConsole.Write('\n');
					break;
				}
				if (key == '\b')
				{
					if (length > 0)
					{
						length--;
						LimineConsole.Write('\b');
					}
				}
				else if (length < buffer.Length && length < LimineConsole.MaximumInputLength)
				{
					buffer[length] = key;
					length++;
					LimineConsole.Write(key);
				}
			}

			if (Matches(buffer, length, "help"))
				LimineConsole.Write("Commands: help, clear, quit\n");
			else if (Matches(buffer, length, "clear"))
				LimineConsole.Clear();
			else if (Matches(buffer, length, "quit"))
			{
				LimineConsole.Write("MOSA X64 SHELL STOPPED\n");
				Halt("");
			}
			else if (length != 0)
				LimineConsole.Write("Unknown command. Type help.\n");
		}
	}

	private static bool Matches(char[] buffer, int length, string command) =>
		length == command.Length && MatchesPrefix(buffer, length, command);

	private static bool MatchesPrefix(char[] buffer, int length, string command)
	{
		if (length < command.Length)
			return false;
		for (var i = 0; i < command.Length; i++)
		{
			var c = buffer[i];
			if (c >= 'A' && c <= 'Z')
				c = (char)(c + 32);
			if (c != command[i])
				return false;
		}
		return true;
	}

	private static void Halt(string message)
	{
		for (var i = 0; i < message.Length; i++)
			LimineConsole.Serial(message[i]);
		while (true)
			Native.Hlt();
	}
}
