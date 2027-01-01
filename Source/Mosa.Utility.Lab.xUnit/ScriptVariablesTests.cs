// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text.RegularExpressions;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class ScriptVariablesTests
{
	[Fact]
	public void VariablesExpandSnapshotsGlobalsAndEscapes()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaScript-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			var path = Path.Combine(home, "test.script");
			var variables = new ScriptVariables(host, path, new Dictionary<string, string> { ["choice"] = "passed" });

			Assert.True(variables.TryAssignment("@choice = default"));
			Assert.True(variables.TryAssignment("@first=@sequence"));
			Assert.True(variables.TryAssignment("@snapshot = @first"));
			Assert.True(variables.TryAssignment("@first=changed"));
			Assert.Equal("passed 1 changed 2 3 @name @9 @", variables.Expand("@choice @snapshot @first @sequence @sequence @@name @9 @"));
			Assert.Equal($"{home}|{home}|{host.InstanceId}|{host.BoundPort}", variables.Expand("@home|@scriptdir|@instance|@port"));
			Assert.Matches(@"^\d{4}-\d{2}-\d{2} \d{2}-\d{2}-\d{2}$", variables.Expand("@date @time"));
			Assert.Throws<LabException>(() => variables.TryAssignment("@home=other"));
			Assert.Throws<LabException>(() => variables.Expand("@missing"));
			Assert.Throws<LabException>(() => variables.Expand("@Choice"));
			Assert.Equal("1", new ScriptVariables(host, path).Expand("@sequence"));

			var mac1 = variables.Expand("@random-mac");
			var mac2 = variables.Expand("@random-mac");
			Assert.Matches(new Regex("^52-54-00-([0-9a-f]{2}-){2}[0-9a-f]{2}$"), mac1);
			Assert.NotEqual(mac1, mac2);
			Assert.True(variables.TryAssignment("@saved=@random-mac"));
			var saved = variables.Expand("@saved");
			Assert.Equal(saved + " " + saved, variables.Expand("@saved @saved"));

			host.Devices.Register(new DeviceConfig { Name = "occupied", Mac = "52-54-00-00-00-01" });
			var candidates = new Queue<int>(new[] { 1, 2, 2, 3 });
			var collisionTest = new ScriptVariables(host, path, null, () => candidates.Dequeue());
			Assert.Equal("52-54-00-00-00-02", collisionTest.Expand("@random-mac"));
			Assert.Equal("52-54-00-00-00-03", collisionTest.Expand("@random-mac"));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public void StartupScriptUsesPassedValuesAndStopsOnUndefinedVariables()
	{
		var root = Path.Combine(Path.GetTempPath(), "MosaScript-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);

		try
		{
			var home = Path.Combine(root, "home");
			var path = Path.Combine(root, "setup.script");
			File.WriteAllText(path, "@name=default\n@mac=@random-mac\nregister device name=@name mac=@mac kind=virtual-qemu platform=x86\nboot-options device=@name value=@@literal\n");
			var passed = new Dictionary<string, string> { ["name"] = "passed" };

			using var host = LabHost.Start(new LabOptions(home, 0, null, path, true, passed));
			Assert.Equal(0, host.ScriptExitCode);
			Assert.Equal("value=@literal", host.Devices.Find("passed").BootOptions);
			Assert.Null(host.Devices.Find("default"));

			File.WriteAllText(path, "# line one\nregister name=@missing kind=virtual-qemu\n");
			Assert.Equal(2, ScriptRunner.Run(host, path));
			Assert.Contains(host.Log.Tail(20), line => line.Contains("setup.script:2:") && line.Contains("@missing"));
			File.WriteAllText(path, "@port=123\n");
			Assert.Equal(2, ScriptRunner.Run(host, path));
			Assert.Contains(host.Log.Tail(20), line => line.Contains("setup.script:1:") && line.Contains("@port"));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public void IndentedScriptMatchesUnindentedScript()
	{
		var root = Path.Combine(Path.GetTempPath(), "MosaScript-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);

		try
		{
			var lines = new[]
			{
				"# comment with @undefined",
				"",
				"@name = vm",
				"@pause = 2s",
				"register device name=@name mac=52-54-00-aa-00-44 kind=virtual-qemu platform=x86",
				"select @name",
				"delay @pause",
				"config qemu-extra=\"-device virtio-vga -parallel none\"",
				"boot-options ui=gui wallpaper=mosa",
			};
			var snapshots = new List<(string Config, string BootOptions, TimeSpan[] Delays)>();

			foreach (var indented in new[] { false, true })
			{
				var home = Path.Combine(root, indented ? "indented" : "plain");
				var path = Path.Combine(root, indented ? "indented.script" : "plain.script");
				var scriptLines = indented ? lines.Select(line => "\t  " + line + " \t") : lines;
				File.WriteAllLines(path, scriptLines);
				using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
				var delays = new List<TimeSpan>();

				Assert.Equal(0, ScriptRunner.Run(host, path, null, delays.Add));
				var device = host.Devices.Find("vm");
				Assert.NotNull(device);
				snapshots.Add((device.Config.ToText(), device.BootOptions, delays.ToArray()));
			}

			Assert.Equal(snapshots[0].Config, snapshots[1].Config);
			Assert.Contains("qemu-extra=-device virtio-vga -parallel none", snapshots[1].Config);
			Assert.Equal("ui=gui wallpaper=mosa", snapshots[1].BootOptions);
			Assert.Equal(snapshots[0].BootOptions, snapshots[1].BootOptions);
			Assert.Equal(new[] { TimeSpan.FromSeconds(2) }, snapshots[1].Delays);
			Assert.Equal(snapshots[0].Delays, snapshots[1].Delays);
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public void HomeScriptDoesNotReceiveHandedVariables()
	{
		var root = Path.Combine(Path.GetTempPath(), "MosaScript-" + Guid.NewGuid().ToString("N"));
		var home = Path.Combine(root, "home");
		Directory.CreateDirectory(home);

		try
		{
			var path = Path.Combine(root, "setup.script");
			File.WriteAllText(path, "@fallback=handed\n");
			File.WriteAllText(Path.Combine(home, "lab.script"), "register name=@name kind=virtual-qemu\n");
			using var host = LabHost.Start(new LabOptions(home, 0, null, path, true, new Dictionary<string, string> { ["name"] = "passed" }));

			Assert.Equal(0, host.ScriptExitCode);
			Assert.Empty(host.Devices.Devices);
			Assert.Contains(host.Log.Tail(20), line => line.Contains("lab.script:1:") && line.Contains("@name"));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}
}
