// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.TestSupport;
using Xunit;
using Xunit.Abstractions;

namespace Mosa.Utility.Lab.xUnit;

public sealed class TemplateTests : IDisposable
{
	private readonly SocketTestSession session;

	public TemplateTests(ITestOutputHelper output) => session = new SocketTestSession(output.WriteLine);

	public void Dispose() => session.DisposeAsync().AsTask().GetAwaiter().GetResult();

	[Fact]
	public void StandardTemplatesAreSeededWithoutReplacingEditsAndCanBeDisabled()
	{
		var root = Path.Combine(Path.GetTempPath(), "MosaTemplates-" + Guid.NewGuid().ToString("N"));
		var home = Path.Combine(root, "home");
		var templates = Path.Combine(home, "templates");
		Directory.CreateDirectory(templates);
		File.WriteAllText(Path.Combine(templates, "sdl-display.txt"), "qemu-display=custom\n");

		try
		{
			using (var host = LabHost.Start(new LabOptions(home, 0, null, null, true)))
			{
				Assert.Equal(6, Directory.GetFiles(templates, "*.txt").Length);
								Assert.True(KeyValues.TryParse(File.ReadAllText(Path.Combine(templates, "qemu-base-riscv64.txt")), out var riscv64, out _));
								Assert.Equal(new Dictionary<string, string> { ["platform"] = "riscv64", ["qemu-machine"] = "virt", ["qemu-cpu"] = "rv64", ["qemu-smp"] = "4", ["qemu-memory"] = "2048" }, riscv64);
				Assert.Equal("qemu-display=custom\n", File.ReadAllText(Path.Combine(templates, "sdl-display.txt")));
				Assert.True(KeyValues.TryParse(File.ReadAllText(Path.Combine(templates, "qemu-base-x86.txt")), out var x86, out _));
				Assert.True(KeyValues.TryParse(File.ReadAllText(Path.Combine(templates, "qemu-base-x64.txt")), out var x64, out _));
				Assert.Equal("x86", x86["platform"]);
				Assert.Equal("x64", x64["platform"]);
				foreach (var pair in new Dictionary<string, string> { ["qemu-machine"] = "q35", ["qemu-cpu"] = "Haswell", ["qemu-smp"] = "4", ["qemu-memory"] = "2048", ["qemu-nic"] = "e1000e", ["qemu-firmware"] = "bios" })
				{
					Assert.Equal(pair.Value, x86[pair.Key]);
					Assert.Equal(pair.Value, x64[pair.Key]);
				}

				Assert.Equal("qemu-display=gtk", File.ReadAllText(Path.Combine(templates, "gtk-display.txt")).Trim());
				Assert.Equal("qemu-firmware=uefi", File.ReadAllText(Path.Combine(templates, "uefi.txt")).Trim());
			}

			File.Delete(Path.Combine(templates, "uefi.txt"));
			using (var host = LabHost.Start(new LabOptions(home, 0, null, null, true, NoTemplateLibrary: true)))
				Assert.False(File.Exists(Path.Combine(templates, "uefi.txt")));

			using (var host = LabHost.Start(new LabOptions(home, 0, null, null, true)))
				Assert.True(File.Exists(Path.Combine(templates, "uefi.txt")));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public void RiscV64RegistersFromTemplateAndRoundTripsThroughConfig()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaTemplates-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("rv", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["template"] = "qemu-base-riscv64" });
			var shown = lab.Show("rv");
			Assert.Equal("riscv64", shown["platform"]);
			Assert.Equal("virt", shown["qemu-machine"]);
			Assert.Equal("rv64", shown["qemu-cpu"]);
			Assert.DoesNotContain("qemu-nic", shown.Keys);
			Assert.DoesNotContain("qemu-firmware", shown.Keys);

			lab.Register("plain", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["platform"] = "x64" });
			lab.Config("plain", new Dictionary<string, string> { ["platform"] = "riscv64" });
			Assert.Equal("riscv64", lab.Show("plain")["platform"]);
		}
		finally
		{
			Directory.Delete(home, true);
		}
	}

	[Fact]
	public void RegisterAndConfigMergeTemplatesAndRejectErrors()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaTemplates-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			var folder = Path.Combine(home, "templates");
			File.WriteAllText(Path.Combine(folder, "first.txt"), "kind=virtual-qemu\nplatform=x86\nqemu-memory=256\nqemu-display=gtk\n");
			File.WriteAllText(Path.Combine(folder, "second.txt"), "qemu-memory=512\nqemu-display=sdl\n");
			File.WriteAllText(Path.Combine(folder, "identity.txt"), "name=bad\n");
			File.WriteAllText(Path.Combine(folder, "mac.txt"), "mac=52-54-00-aa-00-22\n");
			File.WriteAllText(Path.Combine(folder, "unknown.txt"), "not-a-key=value\n");

			var registered = lab.Register("vm", new Dictionary<string, string> { ["mac"] = "52-54-00-aa-00-11", ["template"] = "first,second", ["qemu-display"] = "none" });
			var shown = lab.Show("vm");
			Assert.Equal("virtual-qemu", registered.Kind);
			Assert.Equal("512", shown["qemu-memory"]);
			Assert.Equal("none", shown["qemu-display"]);
			Assert.DoesNotContain("template", shown.Keys);
			lab.BootOptions("vm", "value=@literal");
			Assert.Equal("value=@literal", lab.Show("vm")["options"]);

			lab.Config("vm", new Dictionary<string, string> { ["template"] = "second,first", ["qemu-display"] = "sdl" });
			shown = lab.Show("vm");
			Assert.Equal("256", shown["qemu-memory"]);
			Assert.Equal("sdl", shown["qemu-display"]);
			Assert.Equal("52-54-00-aa-00-11", shown["mac"]);

			var missing = Assert.Throws<LabException>(() => lab.Config("vm", new Dictionary<string, string> { ["template"] = "missing" }));
			Assert.Equal("unknown-template", missing.Code);
			var identity = Assert.Throws<LabException>(() => lab.Config("vm", new Dictionary<string, string> { ["template"] = "identity" }));
			Assert.Equal("bad-value", identity.Code);
			Assert.Contains("identity", identity.Message);
			Assert.Contains("name", identity.Message);
			var forbiddenMac = Assert.Throws<LabException>(() => lab.Register("other", new Dictionary<string, string> { ["template"] = "mac", ["mac"] = "52-54-00-aa-00-12" }));
			Assert.Equal("bad-value", forbiddenMac.Code);
			Assert.Contains("mac", forbiddenMac.Message);
			var missingRegistration = Assert.Throws<LabException>(() => lab.Register("other", new Dictionary<string, string> { ["template"] = "missing", ["mac"] = "52-54-00-aa-00-12" }));
			Assert.Equal("unknown-template", missingRegistration.Code);
			var unknown = Assert.Throws<LabException>(() => lab.Register("other", new Dictionary<string, string> { ["template"] = "unknown", ["mac"] = "52-54-00-aa-00-12" }));
			Assert.Equal("unknown-key", unknown.Code);
			Assert.Contains("unknown", unknown.Message);
			Assert.Contains("not-a-key", unknown.Message);
			Assert.Equal("256", lab.Show("vm")["qemu-memory"]);

			var reused = lab.Register("vm", new Dictionary<string, string> { ["mac"] = "52-54-00-aa-00-11", ["kind"] = "virtual-qemu", ["platform"] = "x86", ["template"] = "second", ["if-missing"] = "true" });
			Assert.Equal("52-54-00-aa-00-11", reused.Mac);
			Assert.Equal("256", lab.Show("vm")["qemu-memory"]);
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public async Task TemplateCommandAppliesAndPersistsTemplatesWithConfigErrorsAndLeases()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaTemplates-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));
			var folder = Path.Combine(home, "templates");
			File.WriteAllText(Path.Combine(folder, "first.txt"), "qemu-memory=256\nqemu-display=gtk\n");
			File.WriteAllText(Path.Combine(folder, "second.txt"), "qemu-memory=512\n");
			File.WriteAllText(Path.Combine(folder, "identity.txt"), "name=bad\n");
			File.WriteAllText(Path.Combine(folder, "mac.txt"), "mac=52-54-00-aa-00-22\n");

			using var connection = new System.Net.Sockets.TcpClient();
			await session.ConnectLabAsync(connection, host.BoundPort);
			using var reader = new StreamReader(connection.GetStream());
			using var writer = new StreamWriter(connection.GetStream()) { AutoFlush = true };
			Assert.StartsWith("* lab ready", await session.ReadLineAsync(reader));

			async Task<string> Command(string line)
			{
				await session.WriteLineAsync(writer, line);
				var reply = await session.ReadLineAsync(reader);

				while (reply?.StartsWith('*') == true)
					reply = await session.ReadLineAsync(reader);

				return reply;
			}

			Assert.StartsWith("OK", await Command("register name=vm mac=52-54-00-aa-00-11 kind=virtual-qemu platform=x86"));
			Assert.StartsWith("ERR no-target", await Command("template first"));
			Assert.Equal("OK selected=vm", await Command("select vm"));
			Assert.Equal("OK device=vm updated keys=qemu-memory,qemu-display", await Command("template first, second"));
			var device = host.Devices.Find("vm");
			Assert.True(KeyValues.TryParse(File.ReadAllText(device.DeviceFilePath), out var saved, out _));
			Assert.Equal("512", saved["qemu-memory"]);
			Assert.Equal("gtk", saved["qemu-display"]);
			Assert.DoesNotContain("template", saved.Keys);
			Assert.StartsWith("OK device=vm updated", await Command("template device=vm second,first"));
			Assert.True(KeyValues.TryParse(File.ReadAllText(device.DeviceFilePath), out saved, out _));
			Assert.Equal("256", saved["qemu-memory"]);
			var beforeErrors = File.ReadAllText(device.DeviceFilePath);
			Assert.StartsWith("ERR unknown-template", await Command("template missing"));
			Assert.StartsWith("ERR bad-value", await Command("template identity"));
			Assert.StartsWith("ERR bad-value", await Command("template mac"));
			Assert.StartsWith("ERR bad-command", await Command("template device=vm"));
			Assert.StartsWith("ERR bad-command", await Command("template device=vm qemu-memory=4 first"));
			Assert.Equal(beforeErrors, File.ReadAllText(device.DeviceFilePath));

			using var other = await session.RunBlockingAsync("lab client connect", host, () => new LabClient("127.0.0.1", host.BoundPort));
			var busy = await Assert.ThrowsAsync<LabException>(() => session.RunBlockingAsync("template request", other, () => { other.Template("vm", "second"); }));
			Assert.Equal("device-busy", busy.Code);
			Assert.Equal(beforeErrors, File.ReadAllText(device.DeviceFilePath));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public void TemplateClientSupportsSelectedAndExplicitDevices()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaTemplates-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("vm", new Dictionary<string, string> { ["mac"] = "52-54-00-aa-00-11", ["kind"] = "virtual-qemu", ["platform"] = "x86" });
			lab.Select("vm");
			lab.Template(null, "sdl-display");
			Assert.Equal("sdl", lab.Show("vm")["qemu-display"]);
			lab.Template("vm", "sdl-display, gtk-display");
			Assert.Equal("gtk", lab.Show("vm")["qemu-display"]);
			Assert.Equal("unknown-template", Assert.Throws<LabException>(() => lab.Template("vm", "missing")).Code);
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}

	[Fact]
	public void TemplatesAreAvailableToStartupScriptsAndSeedingFailureIsLogged()
	{
		var root = Path.Combine(Path.GetTempPath(), "MosaTemplates-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);

		try
		{
			var script = Path.Combine(root, "startup.script");
			File.WriteAllText(script, "register name=vm kind=virtual-qemu template=qemu-base-x86,sdl-display\n");
			using (var host = LabHost.Start(new LabOptions(Path.Combine(root, "seeded"), 0, null, script, true)))
			{
				Assert.Equal(0, host.ScriptExitCode);
				Assert.Equal("sdl", host.Devices.Find("vm").Config.QemuDisplay);
			}

			var blocked = Path.Combine(root, "blocked");
			Directory.CreateDirectory(blocked);
			File.WriteAllText(Path.Combine(blocked, "templates"), "not a directory");
			using var other = LabHost.Start(new LabOptions(blocked, 0, null, null, true));
			Assert.Contains(other.Log.Tail(20), line => line.Contains("could not create template directory"));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}
}
