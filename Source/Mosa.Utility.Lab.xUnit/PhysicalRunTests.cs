// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net.Sockets;
using System.Text;
using Mosa.Utility.Lab;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

// The physical path without hardware: a device whose serial
// is the connect-back stream. The test plays the guest - it
// connects to the lab's port, presents the run's token from
// the run record, and speaks the serial the checks wait for.
public class PhysicalRunTests
{
	static string TempFolder(string name)
	{
		var folder = Path.Combine(Path.GetTempPath(), name + "-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(folder);
		return folder;
	}

	static string LooseSet()
	{
		var folder = TempFolder("MosaLabLoose");
		Directory.CreateDirectory(Path.Combine(folder, "files"));
		File.WriteAllBytes(Path.Combine(folder, "kernel.bin"), Encoding.ASCII.GetBytes("MOSA-KERNEL-TEST-BYTES"));
		File.WriteAllBytes(Path.Combine(folder, "files", "TEST.TXT"), Encoding.ASCII.GetBytes("This is a test file."));
		File.WriteAllText(Path.Combine(folder, "manifest.json"),
			"{\"name\":\"Nova\",\"arch\":\"x64\",\"profile\":\"SMP\",\"build\":\"b7\",\"form\":\"loose\",\"artifact\":\"kernel.bin\",\"files\":[{\"path\":\"TEST.TXT\",\"size\":20}]}");
		return folder;
	}

	[Fact]
	public async Task UdpSerialRunPassesWhenTheGuestConnectsBack()
	{
		var home = TempFolder("MosaLabHome");

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("laptop", new Dictionary<string, string>
			{
				["kind"] = "physical",
				["arch"] = "x64",
				["mac"] = "00-11-22-33-44-55",
				["serial"] = "udp",
			});
			lab.FileImage("laptop", LooseSet());

			var checks = Path.Combine(home, "ok.checks");
			File.WriteAllText(checks, "1,BootOK,contains \"##OK##\"\n");

			var handle = lab.Run("laptop", checks, 30);

			var runRecord = File.ReadAllText(Directory.GetFiles(home, "run.txt", SearchOption.AllDirectories).Single());
			var token = runRecord.Split('\n').First(line => line.StartsWith("token="))["token=".Length..].Trim();

			using var guest = new TcpClient();
			await guest.ConnectAsync("127.0.0.1", lab.BoundPort);
			var stream = guest.GetStream();

			// The greeting line, read byte-wise so nothing else
			// is consumed.
			while (stream.ReadByte() is var value && value >= 0 && value != '\n')
			{
			}

			var tokenBytes = Encoding.ASCII.GetBytes(token + "\n");
			await stream.WriteAsync(tokenBytes, 0, tokenBytes.Length);
			var serial = Encoding.ASCII.GetBytes("##OK##\r\n");
			await stream.WriteAsync(serial, 0, serial.Length);

			var result = await handle.Completion.WaitAsync(TimeSpan.FromSeconds(15));
			Assert.Equal("PASS", result.Result);
			Assert.Equal(8, result.SerialBytes);
		}
		finally
		{
			Directory.Delete(home, true);
		}
	}
}
