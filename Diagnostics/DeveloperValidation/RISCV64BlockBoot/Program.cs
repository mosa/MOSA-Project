// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Disks;
using Mosa.DeviceSystem.Framework;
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
		var success = false;
		try
		{
			var service = Kernel.ServiceManager.GetFirstService<DeviceService>();
			var controller = service?.GetFirstDevice<IDiskControllerDevice>(DeviceStatus.Online)?.DeviceDriver as IDiskControllerDevice;
			var disk = service?.GetFirstDevice<IDiskDevice>(DeviceStatus.Online)?.DeviceDriver as IDiskDevice;
			var partition = service?.GetFirstDevice<IPartitionDevice>(DeviceStatus.Online)?.DeviceDriver as IPartitionDevice;
			var sector = new byte[512];
			var controllerRead = controller != null && controller.ReadBlock(0, 0, 1, sector);
			var signature = controllerRead && sector[0] == (byte)'M' && sector[1] == (byte)'O' && sector[2] == (byte)'S' && sector[3] == (byte)'A' && sector[510] == 0x55 && sector[511] == 0xAA;
			var diskRead = disk != null && !disk.CanWrite && disk.BlockSize == 512 && disk.TotalBlocks == 32768;
			var partitionValid = partition != null && !partition.CanWrite && partition.StartBlock == 2048 && partition.BlockCount == 30720 && partition.BlockSize == 512;
			var writeRejected = controller != null && !controller.CanWrite(0) && !controller.WriteBlock(0, 0, 1, sector) && !disk.WriteBlock(0, 1, sector);
			var contents = FileManager.ReadAllBytes("TEST.TXT");
			var expected = new byte[] { (byte)'M', (byte)'O', (byte)'S', (byte)'A', (byte)'-', (byte)'R', (byte)'V', (byte)'6', (byte)'4', (byte)'-', (byte)'B', (byte)'L', (byte)'O', (byte)'C', (byte)'K', (byte)'-', (byte)'F', (byte)'A', (byte)'T', (byte)'\n' };
			var fatValid = contents != null && contents.Length == expected.Length;
			if (fatValid)
				for (var index = 0; index < expected.Length; index++)
					fatValid &= contents[index] == expected[index];
			success = signature && diskRead && partitionValid && writeRejected && fatValid && FileManager.Exists("TEST.TXT");
			Debug.WriteLineM1("I", "block", "controller.read", "value", controllerRead ? 1UL : 0UL);
			Debug.WriteLineM1("I", "block", "disk.online", "value", diskRead ? 1UL : 0UL);
			Debug.WriteLineM1("I", "block", "partition.online", "value", partitionValid ? 1UL : 0UL);
			Debug.WriteLineM1("I", "block", "write.rejected", "value", writeRejected ? 1UL : 0UL);
			Debug.WriteLineM1("I", "block", "fat.contents", "value", fatValid ? 1UL : 0UL);
		}
		catch (System.Exception exception)
		{
			Debug.WriteLineM1("E", "block", "probe.exception", "message", exception.Message);
		}
		WriteLine(success ? "MOSA-RV64-BLOCK-PASS" : "FAIL");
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
