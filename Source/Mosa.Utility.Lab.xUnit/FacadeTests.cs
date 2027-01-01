// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class FacadeTests
{
	private static string TempHome()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLabFacade-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(home);
		return home;
	}

	[Fact]
	public void LabFacadeDrivesTheLabInProcess()
	{
		var home = TempHome();

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));

			Assert.Contains("protocol=1", lab.Version());

			var device = lab.Register("bench-1", new Dictionary<string, string>
			{
				["kind"] = "physical",
				["platform"] = "x64",
				["mac"] = "18-03-73-4b-8e-1f",
			});

			Assert.Equal("18-03-73-4b-8e-1f", device.Mac);

			lab.Select("bench-1");
			Assert.Equal("bench-1", lab.Selected());
			Assert.Single(lab.ListDevices());
			Assert.Equal("unknown", lab.PowerStatus("bench-1"));

			lab.ConfigLab(new Dictionary<string, string> { ["keep-runs"] = "3" });
			Assert.Equal("3", lab.ShowLab()["keep-runs"]);

			var error = Assert.Throws<LabException>(() => lab.Show("nope"));
			Assert.Equal("unknown-device", error.Code);

			var replacement = lab.Register("bench-1", new Dictionary<string, string>
			{
				["kind"] = "physical",
				["platform"] = "x86",
				["mac"] = "18-03-73-4b-8e-1f",
			}, overrideExisting: true);

			Assert.Equal(device.Mac, replacement.Mac);
			Assert.Equal("x86", lab.Show("bench-1")["platform"]);
		}
		finally
		{
			Directory.Delete(home, true);
		}
	}

	[Fact]
	public void ScriptRunnerExitCodes()
	{
		var home = TempHome();

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));

			var good = Path.Combine(home, "good.script");
			File.WriteAllText(good, "register device kind=physical name=bench-2 platform=x64 mac=18-03-73-4b-8e-20\n");
			Assert.Equal(0, ScriptRunner.Run(host, good));
			Assert.NotNull(host.Devices.Find("bench-2"));

			var bad = Path.Combine(home, "bad.script");
			File.WriteAllText(bad, "bogus-command here\n");
			Assert.Equal(2, ScriptRunner.Run(host, bad));
		}
		finally
		{
			Directory.Delete(home, true);
		}
	}

	[Fact]
	public void DuplexPipeCarriesBothWays()
	{
		var pipe = new DuplexPipe();
		var writer = new StreamWriter(pipe.ClientEnd) { AutoFlush = true };
		var reader = new StreamReader(pipe.ServerEnd);

		writer.WriteLine("hello");
		Assert.Equal("hello", reader.ReadLine());

		var back = new StreamWriter(pipe.ServerEnd) { AutoFlush = true };
		var forth = new StreamReader(pipe.ClientEnd);
		back.WriteLine("world");
		Assert.Equal("world", forth.ReadLine());
	}
}
