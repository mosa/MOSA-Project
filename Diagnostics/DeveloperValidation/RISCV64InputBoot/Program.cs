// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceDriver.VirtIO.Devices;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.Keyboard;
using Mosa.DeviceSystem.Mouse;
using Mosa.DeviceSystem.Services;
using Mosa.Kernel.BareMetal;
using Mosa.Runtime;
using Mosa.Runtime.Plug;
using Mosa.Runtime.RISCV64;

public static class Program
{
	private static VirtIOInputMouse mouse;
	private static int lastX = -1;
	private static int lastY = -1;
	private static MouseState lastState = MouseState.None;
	private static bool ready;

	[Plug("Mosa.Runtime.StartUp::BootOptions")]
	public static void SetBootOptions() => BootSettings.EnableDebugOutput = true;

	public static void Main()
	{
		var service = Kernel.ServiceManager.GetFirstService<DeviceService>();
		var keyboard = service?.GetFirstDevice<IKeyboard>(DeviceStatus.Online)?.DeviceDriver as IKeyboard;
		mouse = null;
		foreach (var candidate in service?.GetDevices<IMouseDevice>(DeviceStatus.Online) ?? new System.Collections.Generic.List<Device>())
			if (candidate.DeviceDriver is VirtIOInputMouse pointer)
				mouse = pointer;
		if (mouse != null)
			mouse.SetScreenResolution(640, 480);
		ready = keyboard != null && mouse != null;
		Debug.WriteLineM1("I", "input", "keyboard.online", "value", keyboard == null ? 0UL : 1UL);
		Debug.WriteLineM1("I", "input", "mouse.online", "value", mouse == null ? 0UL : 1UL);
		WriteLine(ready ? "MOSA-RV64-INPUT-READY" : "FAIL");
		if (!ready)
		{
			new Pointer(0x100000).Store32(0, 1);
			while (true)
				Native.Nop();
		}

		while (true)
		{
			var key = keyboard.GetKeyPressed(false, true);
			if (key != null)
			{
				Debug.WriteLineM1("I", "input", "key.type", "value", (ulong)key.KeyType);
				Debug.WriteLineM1("I", "input", "key.character", "value", key.Character);
				Debug.WriteLineM1("I", "input", "key.shift", "value", key.Shift ? 1UL : 0UL);
				if (key.Character == 'q')
					break;
			}
			mouse.Poll();
			if (mouse.X != lastX || mouse.Y != lastY || mouse.State != lastState)
			{
				lastX = (int)mouse.X;
				lastY = (int)mouse.Y;
				lastState = mouse.State;
				Debug.WriteLineM1("I", "input", "pointer.x", "value", mouse.X);
				Debug.WriteLineM1("I", "input", "pointer.y", "value", mouse.Y);
				Debug.WriteLineM1("I", "input", "pointer.state", "value", (ulong)mouse.State);
			}
			Platform.Scheduler.Yield();
		}
		WriteLine("MOSA-RV64-INPUT-PASS");
		new Pointer(0x100000).Store32(0, 0x5555);
		while (true)
			Native.Nop();
	}

	private static void WriteLine(string value)
	{
		foreach (var character in value)
			new Pointer(0x10000000).Store8(0, (byte)character);
		new Pointer(0x10000000).Store8(0, (byte)'\n');
	}
}
