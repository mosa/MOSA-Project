// Copyright (c) MOSA Project. Licensed under the New BSD License.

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
