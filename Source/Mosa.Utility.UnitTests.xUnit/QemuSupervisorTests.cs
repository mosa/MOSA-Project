// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using System.Reflection;
using Mosa.Utility.UnitTests;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class QemuSupervisorTests
{
	[Fact]
	public void ConfigurePreservesQemuArgumentsAndRedirectsInput()
	{
		var startInfo = new ProcessStartInfo { FileName = "qemu with spaces", Arguments = "-serial tcp:127.0.0.1:1234 -snapshot" };
		var supervisor = typeof(UnitTestEngine).Assembly.GetType("Mosa.Utility.UnitTests.QemuSupervisor", throwOnError: true);

		supervisor.GetMethod("Configure", BindingFlags.Public | BindingFlags.Static).Invoke(null, [startInfo]);

		Assert.True(startInfo.RedirectStandardInput);
		Assert.Empty(startInfo.Arguments);
		Assert.Equal("--qemu-supervisor", startInfo.ArgumentList[^3]);
		Assert.Equal("qemu with spaces", startInfo.ArgumentList[^2]);
		Assert.Equal("-serial tcp:127.0.0.1:1234 -snapshot", startInfo.ArgumentList[^1]);

		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(typeof(UnitTestEngine).Assembly.Location, startInfo.ArgumentList[0]);
			Assert.Equal(4, startInfo.ArgumentList.Count);
			Assert.NotEqual(Path.Combine(Path.GetDirectoryName(typeof(UnitTestEngine).Assembly.Location), "Mosa.Utility.UnitTests"), startInfo.FileName);
		}
	}
}
