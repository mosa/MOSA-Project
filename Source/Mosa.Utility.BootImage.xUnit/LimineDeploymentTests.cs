// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Utility.BootImage.xUnit;

public sealed class LimineDeploymentTests
{
	[Fact]
	public async Task ConcurrentDeploymentsPreserveEachImageOutsideTheBootArea()
	{
		var paths = Enumerable.Range(0, 2)
			.Select(_ => Path.Combine(Path.GetTempPath(), $"mosa-limine-{Guid.NewGuid():N}.img"))
			.ToArray();
		var images = paths.Select((_, index) => Enumerable.Range(0, 2 * 1024 * 1024)
			.Select(position => (byte)(position * (index + 3) + index)).ToArray()).ToArray();

		try
		{
			for (var index = 0; index < paths.Length; index++)
				File.WriteAllBytes(paths[index], images[index]);

			await Task.WhenAll(paths.Select(path => Task.Run(() => Limine.Deploy(path))));

			for (var index = 0; index < paths.Length; index++)
			{
				var deployed = File.ReadAllBytes(paths[index]);
				Assert.Equal(images[index].Length, deployed.Length);
				Assert.Equal(images[index][218..224], deployed[218..224]);
				Assert.Equal(images[index][440..510], deployed[440..510]);
				Assert.Equal(images[index][(2048 * 512)..], deployed[(2048 * 512)..]);
			}
		}
		finally
		{
			foreach (var path in paths)
				File.Delete(path);
		}
	}
}
