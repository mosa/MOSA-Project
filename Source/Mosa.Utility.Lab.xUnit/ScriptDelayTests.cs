// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class ScriptDelayTests
{
	[Theory]
	[InlineData("0", 0)]
	[InlineData("10", 10)]
	[InlineData("10s", 10)]
	[InlineData("1m", 60)]
	[InlineData("2h", 7200)]
	[InlineData("1h2m30s", 3750)]
	[InlineData("1m30s", 90)]
	public void ParsesDurations(string text, int seconds)
	{
		Assert.True(ScriptDelay.TryParse(text, out var duration));
		Assert.Equal(TimeSpan.FromSeconds(seconds), duration);
	}

	[Theory]
	[InlineData("")]
	[InlineData("s")]
	[InlineData("-1s")]
	[InlineData("1.5s")]
	[InlineData("1m30")]
	[InlineData("1d")]
	[InlineData("1s 2s")]
	[InlineData("999999999999999999999999h")]
	public void RejectsMalformedOrOverflowingDurations(string text)
	{
		Assert.False(ScriptDelay.TryParse(text, out _));
	}

	[Fact]
	public void LongDelayKeepsTheScriptConnectionActive()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaDelay-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			var path = Path.Combine(home, "test.script");
			File.WriteAllText(path, "register name=vm kind=virtual-qemu platform=x86 mac=52-54-00-aa-00-77\nconfig device=vm qemu-memory=512\n@wait=2m\ndelay @wait\nconfig device=vm qemu-memory=1024\n");
			var waits = new List<TimeSpan>();
			var timestamps = new List<DateTimeOffset>();

			var result = ScriptRunner.Run(host, path, null, duration =>
			{
				waits.Add(duration);
				var device = host.Devices.Find("vm");
				Assert.True(device.IsLeased);
				timestamps.Add(device.LeaseHolder.LastActivity);
				Thread.Sleep(10);
			});

			Assert.Equal(0, result);
			Assert.Equal(new[] { TimeSpan.FromSeconds(50), TimeSpan.FromSeconds(50), TimeSpan.FromSeconds(20) }, waits);
			Assert.True(timestamps[1] > timestamps[0]);
			Assert.True(timestamps[2] > timestamps[1]);
			Assert.Equal("1024", host.Devices.Find("vm").Config.QemuMemory);
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public async Task KeepalivePreservesInterleavedRunVerdicts()
	{
		var pipe = new DuplexPipe();
		using var server = pipe.ServerEnd;
		var writer = new StreamWriter(server) { AutoFlush = true };
		await writer.WriteLineAsync("* lab ready");
		using var client = new ScriptClient(pipe.ClientEnd);
		var responder = Task.Run(() =>
		{
			var reader = new StreamReader(server);
			Assert.Equal("show lab", reader.ReadLine());
			writer.WriteLine("OK device=vm run=2 result=PASS");
			writer.WriteLine("OK device=vm run=1 result=PASS");
			writer.WriteLine("OK lab keys=0");
		});

		Assert.Equal("OK lab keys=0", client.Transact("show lab", preserveRunResults: true)[^1]);
		Assert.Contains("run=1", client.WaitForLine(line => line.Contains("run=1"), TimeSpan.FromSeconds(1)));
		Assert.Contains("run=2", client.WaitForLine(line => line.Contains("run=2"), TimeSpan.FromSeconds(1)));
		await responder.WaitAsync(TimeSpan.FromSeconds(5));
	}

	[Fact]
	public void InvalidDelayStopsScript()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaDelay-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			var path = Path.Combine(home, "test.script");
			File.WriteAllText(path, "delay 1m30\n");
			Assert.Equal(2, ScriptRunner.Run(host, path, null, _ => throw new InvalidOperationException()));
			Assert.Contains(host.Log.Tail(10), line => line.Contains("test.script:1:") && line.Contains("invalid delay"));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}
}
