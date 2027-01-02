// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class LabHomeTests
{
	[Fact]
	public void ReplaceFolderReplacesExistingContents()
	{
		var root = Path.Combine(Path.GetTempPath(), "MosaLabReplaceFolder-" + Guid.NewGuid().ToString("N"));
		var folder = Path.Combine(root, "image");
		var staging = folder + ".new";
		Directory.CreateDirectory(folder);
		File.WriteAllText(Path.Combine(folder, "old.txt"), "old");

		try
		{
			Directory.CreateDirectory(staging);
			File.WriteAllText(Path.Combine(staging, "new.txt"), "first");
			LabHome.ReplaceFolder(staging, folder);

			Assert.False(Directory.Exists(staging));
			Assert.False(File.Exists(Path.Combine(folder, "old.txt")));
			Assert.Equal("first", File.ReadAllText(Path.Combine(folder, "new.txt")));

			Directory.CreateDirectory(staging);
			File.WriteAllText(Path.Combine(staging, "replacement.txt"), "second");
			LabHome.ReplaceFolder(staging, folder);

			Assert.False(Directory.Exists(staging));
			Assert.False(File.Exists(Path.Combine(folder, "new.txt")));
			Assert.Equal("second", File.ReadAllText(Path.Combine(folder, "replacement.txt")));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}
}
