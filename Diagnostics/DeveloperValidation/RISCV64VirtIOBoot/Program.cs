// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.Network;
using Mosa.DeviceSystem.Services;
using Mosa.Kernel.BareMetal;
using Mosa.Runtime;
using Mosa.Runtime.Plug;
using Mosa.Runtime.RISCV64;

public static class Program
{
	[Plug("Mosa.Runtime.StartUp::BootOptions")]
	public static void SetBootOptions() => BootSettings.EnableDebugOutput = true;

	public static void Main()
	{
		var service = Kernel.ServiceManager.GetFirstService<DeviceService>();
		var device = service?.GetFirstDevice<INetworkDevice>(DeviceStatus.Online);
		var network = device?.DeviceDriver as INetworkDevice;
		var mac = network?.MACAddress;
		var success = mac != null && mac.Length == 6 && (mac[0] & 1) == 0;
		if (mac != null)
			for (var index = 0; index < mac.Length; index++)
				Debug.WriteLineM1("I", "virtio", "network.mac", "octet", mac[index]);
		WriteLine(success ? "MOSA-RV64-VIRTIO-NET" : "FAIL");
		new Pointer(0x100000).Store32(0, success ? 0x5555u : 1u);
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
