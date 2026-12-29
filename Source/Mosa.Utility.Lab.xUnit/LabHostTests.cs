// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Lab;
using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class LabHostTests
{
	[Fact]
	public async Task StartCreatesHomeAndShutsDown()
	{
		var home = Path.Combine(Path.GetTempPath(), "MosaLab-" + Guid.NewGuid().ToString("N"));

		try
		{
			using var host = LabHost.Start(new LabOptions(home, 0, null, null, true));

			Assert.True(Directory.Exists(home));

			host.RequestShutdown("test");
			await host.Completion.WaitAsync(TimeSpan.FromSeconds(5));
		}
		finally
		{
			if (Directory.Exists(home))
				Directory.Delete(home, true);
		}
	}
}
