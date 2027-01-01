// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Utility.Lab.xUnit;

// Startup reconciliation (spec 16.3): a home left behind by a
// lab that died mid-run. The next lab on the home closes the
// stale RUNNING record as ABORTED - and starts normally.
public class ReconcileTests
{
	[Theory]
	[InlineData("arch=x86\n", "x86")]
	[InlineData("arch=x86\nplatform=x64\n", "x64")]
	public void LegacyDeviceFileIsMigratedOnConfigSave(string platformLines, string expected)
	{
		var home = Path.GetFullPath("MosaLabMigration-" + Guid.NewGuid().ToString("N"));
		var deviceFolder = Path.Combine(home, "52-54-00-aa-00-01-qemu-o");
		Directory.CreateDirectory(deviceFolder);
		var path = Path.Combine(deviceFolder, "device.txt");

		try
		{
			File.WriteAllText(path, "name=qemu-o\nmac=52-54-00-aa-00-01\nkind=virtual-qemu\n" + platformLines);
			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			Assert.Equal(expected, lab.Show("qemu-o")["platform"]);
			lab.Config("qemu-o", new Dictionary<string, string> { ["qemu-memory"] = "512" });
			var saved = File.ReadAllText(path);
			Assert.Contains("platform=" + expected, saved);
			Assert.DoesNotContain("arch=", saved);
		}
		finally
		{
			Directory.Delete(home, true);
		}
	}

	[Fact]
	public void StaleRunningRunIsClosedAsAborted()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLabReconcile-" + Guid.NewGuid().ToString("N"));
		var deviceFolder = Path.Combine(home, "52-54-00-aa-00-01-qemu-o");
		var runFolder = Path.Combine(deviceFolder, "runs", "20260101-000000-9");
		Directory.CreateDirectory(runFolder);

		try
		{
			File.WriteAllText(Path.Combine(deviceFolder, "device.txt"), "name=qemu-o\nmac=52-54-00-aa-00-01\nkind=virtual-qemu\nplatform=x64\n");
			File.WriteAllText(Path.Combine(runFolder, "run.txt"), "run=9\ndevice=qemu-o\nstate=RUNNING\n");
			File.WriteAllText(Path.Combine(home, "instance.txt"), "instance=OLD-999\nport=4199\npid=999999\nstarted=2026-01-01T00:00:00-08:00\n");

			using var lab = new Lab(new LabOptions(home, 0, null, null, true));

			var closed = File.ReadAllText(Path.Combine(runFolder, "run.txt"));
			Assert.Contains("result=ABORTED", closed);
			Assert.DoesNotContain("state=RUNNING", closed);
		}
		finally
		{
			Directory.Delete(home, true);
		}
	}
}
