// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net.Sockets;
using System.Text;
using Mosa.TestSupport;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.Lab.xUnit;

// The physical path without hardware: a device whose serial
// is the connect-back stream. The test plays the guest - it
// connects to the lab's port, presents the run's token from
// the run record, and speaks the serial the checks wait for.
public sealed class PhysicalRunTests : IDisposable
{
	private readonly SocketTestSession session;

	public PhysicalRunTests(ITestOutputHelper output) => session = new SocketTestSession(output.WriteLine);

	public void Dispose() => session.DisposeAsync().AsTask().GetAwaiter().GetResult();

	private static string TempFolder(string name)
	{
		var folder = Path.Combine(Path.GetTempPath(), name + "-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(folder);
		return folder;
	}

	private static string LooseSet()
	{
		var folder = TempFolder("MosaLabLoose");
		Directory.CreateDirectory(Path.Combine(folder, "files"));
		File.WriteAllBytes(Path.Combine(folder, "kernel.bin"), Encoding.ASCII.GetBytes("MOSA-KERNEL-TEST-BYTES"));
		File.WriteAllBytes(Path.Combine(folder, "files", "TEST.TXT"), Encoding.ASCII.GetBytes("This is a test file."));
		File.WriteAllText(Path.Combine(folder, "manifest.txt"),
			"name=Nova\nplatform=x64\nprofile=SMP\nbuild=b7\nform=loose\nartifact=kernel.bin\nfile=TEST.TXT,20\n");
		return folder;
	}

	[Fact]
	public async Task UdpSerialRunPassesWhenTheGuestConnectsBack()
	{
		var home = TempFolder("MosaLabHome");
		string source = null;

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("laptop", new Dictionary<string, string>
			{
				["kind"] = "physical",
				["platform"] = "x64",
				["mac"] = "00-11-22-33-44-55",
				["serial"] = "udp",
			});
			source = LooseSet();
			lab.FileImage("laptop", source);

			var checks = Path.Combine(home, "ok.checks");
			File.WriteAllText(checks, "1,BootOK,contains \"##OK##\"\n");

			var handle = lab.Run("laptop", checks, 30);

			var runRecord = File.ReadAllText(Directory.GetFiles(home, "run.txt", SearchOption.AllDirectories).Single());
			var token = runRecord.Split('\n').First(line => line.StartsWith("token="))["token=".Length..].Trim();

			using var guest = new TcpClient();
			await session.ConnectLabAsync(guest, lab.BoundPort);
			var stream = guest.GetStream();

			// The greeting line, read byte-wise so nothing else
			// is consumed.
			var received = new byte[1];

			await session.RunAsync("guest greeting receive", async token =>
			{
				while (await stream.ReadAsync(received, token) > 0 && received[0] != '\n')
				{
				}
			});

			var tokenBytes = Encoding.ASCII.GetBytes(token + "\n");
			await session.RunAsync("guest token send", token => stream.WriteAsync(tokenBytes, token).AsTask());
			var serial = Encoding.ASCII.GetBytes("##OK##\r\n");
			await session.RunAsync("guest serial send", token => stream.WriteAsync(serial, token).AsTask());

			var result = await session.RunAsync("physical run completion", token => handle.Completion.WaitAsync(token));
			Assert.Equal("PASS", result.Result);
			Assert.Equal(8, result.SerialBytes);
		}
		finally
		{
			Directory.Delete(home, true);
			if (source != null && Directory.Exists(source))
				Directory.Delete(source, true);
		}
	}
}
