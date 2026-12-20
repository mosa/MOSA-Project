// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Utility.BootImage.xUnit;

public class BlockFileStreamDriverTests
{
	[Fact]
	public void ReadsCompleteBlocksAndReportsTruncatedBlocks()
	{
		var path = Path.Combine(Path.GetTempPath(), $"mosa-block-{Guid.NewGuid():N}.img");
		try
		{
			var contents = Enumerable.Range(0, 700).Select(value => (byte)value).ToArray();
			File.WriteAllBytes(path, contents);

			using var driver = new BlockFileStreamDriver(path);
			Assert.Equal(contents[..512], driver.ReadBlock(0, 1));
			var buffer = new byte[512];
			Assert.False(driver.ReadBlock(1, 1, buffer));
			Assert.Equal(contents[512..], buffer[..188]);
			Assert.Throws<EndOfStreamException>(() => driver.ReadBlock(1, 1));
			Assert.False(driver.ReadBlock(2, 1, buffer));
			Assert.Empty(driver.ReadBlock(0, 0));
		}
		finally
		{
			File.Delete(path);
		}
	}
}
