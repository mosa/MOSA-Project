// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;
using Mosa.Utility.Lab;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

// The script-driven composition (spec 13.3): the size
// grammar, the parser with package merging, the semantic
// refusals, and a full compose through the client surface.
public class CompositionTests
{
	[Theory]
	[InlineData("128M", SizeKind.Fixed, 134217728)]
	[InlineData("512", SizeKind.Fixed, 512)]
	[InlineData("auto", SizeKind.Auto, 0)]
	[InlineData("+1GB", SizeKind.Auto, 1073741824)]
	[InlineData("+64M", SizeKind.Auto, 67108864)]
	[InlineData("rest", SizeKind.Rest, 0)]
	public void SizeSpecsParse(string text, SizeKind kind, long bytes)
	{
		var size = SizeSpec.Parse(text, "test");
		Assert.Equal(kind, size.Kind);
		Assert.Equal(bytes, size.Bytes);
	}

	static string Tree()
	{
		var root = Path.Combine(Path.GetTempPath(), "MosaLabScript-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Path.Combine(root, "mosa-kernel"));
		Directory.CreateDirectory(Path.Combine(root, "mosa-system"));
		File.WriteAllBytes(Path.Combine(root, "mosa-kernel", "kernel.bin"), Encoding.ASCII.GetBytes("KERNEL"));
		File.WriteAllText(Path.Combine(root, "mosa-kernel", "package.script"), "name mosa-kernel\narch x64\nfile \\kernel.bin kernel.bin\n");
		File.WriteAllBytes(Path.Combine(root, "mosa-system", "font.fnt"), Encoding.ASCII.GetBytes("FONT"));
		File.WriteAllText(Path.Combine(root, "mosa-system", "package.script"), "name mosa-system\nfile \\fonts\\font.fnt font.fnt\n");
		File.WriteAllBytes(Path.Combine(root, "TEST.TXT"), Encoding.ASCII.GetBytes("This is a test file."));
		return root;
	}

	[Fact]
	public void ParserMergesPackagesInOrder()
	{
		var root = Tree();

		try
		{
			var scriptPath = Path.Combine(root, "build.script");
			File.WriteAllText(scriptPath, "name Scripted\narch x64\nset boot none\npackage mosa-kernel\npackage mosa-system\nfile \\TEST.TXT TEST.TXT\nattribute read-only \\kernel.bin\n");
			var script = CompositionScript.Parse(scriptPath);

			Assert.Equal("Scripted-x64-Default", script.Identity);
			Assert.Equal(BootKind.None, script.Boot);
			var partition = Assert.Single(script.Partitions);
			Assert.Equal(4, partition.Commands.Count); // kernel file, font file, TEST.TXT file, attribute
			Assert.Contains(partition.Commands, each => each is FileCommand file && file.Destination == "fonts/font.fnt");
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public void SwapPartitionRefusesFileCommands()
	{
		var root = Tree();

		try
		{
			var scriptPath = Path.Combine(root, "build.script");
			File.WriteAllText(scriptPath, "name Bad\narch x64\nset boot mbr\npartition swap\n  size 32M\n  filesystem swap\n  file \\x.bin TEST.TXT\n");
			var exception = Assert.Throws<LabException>(() => CompositionScript.Parse(scriptPath));
			Assert.Equal("bad-image", exception.Code);
			Assert.Contains("swap", exception.Message);
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[Fact]
	public void BareScriptComposesThroughTheFacade()
	{
		var root = Tree();
		var home = Path.Combine(Path.GetTempPath(), "MosaLabHome-" + Guid.NewGuid().ToString("N"));

		try
		{
			var scriptPath = Path.Combine(root, "build.script");
			File.WriteAllText(scriptPath, "name Scripted\narch x64\nset boot none\npackage mosa-kernel\npackage mosa-system\n");

			using var lab = new Lab(new LabOptions(home, 0, null, null, true));
			lab.Register("qemu-c", new Dictionary<string, string> { ["kind"] = "virtual-qemu", ["arch"] = "x64" });
			lab.FileImage("qemu-c", scriptPath);

			var show = lab.Show("qemu-c");
			Assert.Equal("Scripted-x64-Default", show["image"]);

			var deviceFolder = Directory.GetDirectories(home).Single(each => each.Contains("qemu-c"));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "build.script")));
			Assert.True(File.Exists(Path.Combine(deviceFolder, "image", "build-report.txt")));
			Assert.Contains("partition (whole image)", File.ReadAllText(Path.Combine(deviceFolder, "image", "build-report.txt")));
		}
		finally
		{
			Directory.Delete(root, true);
			Directory.Delete(home, true);
		}
	}
}
