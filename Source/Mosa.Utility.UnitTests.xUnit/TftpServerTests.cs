// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net;
using System.Text;
using Mosa.TestSupport;
using Mosa.Utility.HardwareDebugger;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.UnitTests.xUnit;

public class TftpServerTests(ITestOutputHelper output)
{
	[SupportedTftpTheory]
	[InlineData("bootcode.bin")]
	[InlineData("start.elf")]
	[InlineData("fixup.dat")]
	[InlineData("config.txt")]
	[InlineData("kernel7.img")]
	[InlineData("bcm2710-rpi-3-b-plus.dtb")]
	[InlineData("bcm2710-rpi-3-b.dtb")]
	public async Task ServesRaspberryPiFilesByTheirRootNames(string fileName)
	{
		var root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"mosa-tftp-pi-{Guid.NewGuid():N}");
		Directory.CreateDirectory(root);
		var content = Encoding.ASCII.GetBytes($"content:{fileName}");
		File.WriteAllBytes(System.IO.Path.Combine(root, fileName), content);

		try
		{
			await using var session = new SocketTestSession(output.WriteLine);
			await session.StartAsync((ready, log, token) =>
				TftpServer.RunAsync(IPAddress.Loopback, 0, root, log, token, ready: ready));
			using var client = new TftpTestClient(session);
			var request = Encoding.ASCII.GetBytes($"\0\u0001{fileName}\0octet\0");
			var response = await client.RequestAsync(request);

			Assert.Equal(new byte[] { 0, 3, 0, 1 }, response.Buffer[..4]);
			Assert.Equal(content, response.Buffer[4..]);
			await client.SendAsync(new byte[] { 0, 4, 0, 1 });
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[UnsupportedTftpFact]
	public async Task UnsupportedPlatformRejectsServerStartup()
	{
		var exception = await Assert.ThrowsAsync<PlatformNotSupportedException>(() =>
			TftpServer.RunAsync(IPAddress.Loopback, 0, System.IO.Path.GetTempPath(), _ => { }, CancellationToken.None));

		Assert.Equal("Secure file handle validation requires Windows or Linux.", exception.Message);
	}
}

internal sealed class SupportedTftpTheoryAttribute : TheoryAttribute
{
	public SupportedTftpTheoryAttribute()
	{
		if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
			Skip = "TFTP secure file validation is supported only on Windows and Linux.";
	}
}

internal sealed class UnsupportedTftpFactAttribute : FactAttribute
{
	public UnsupportedTftpFactAttribute()
	{
		if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
			Skip = "This test covers platforms without TFTP secure file validation.";
	}
}
