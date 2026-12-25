// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Utility.UnitTests;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class UnitTestReadyTimeoutTests
{
	[Theory]
	[InlineData("x86", 15000, 60000)]
	[InlineData("x86", 59999, 60000)]
	[InlineData("x86", 60000, 60000)]
	[InlineData("x86", 90000, 90000)]
	[InlineData("x64", 15000, 120000)]
	[InlineData("x64", 180000, 180000)]
	[InlineData("ARM32", 15000, 15000)]
	[InlineData("ARM64", 15000, 120000)]
	[InlineData("ARM64", 180000, 180000)]
	public void BootBudgetIsSeparateFromConnectionTimeout(string platform, int connectionTimeout, int expected)
	{
		var resolve = typeof(UnitTestEngine).GetMethod("ResolveReadyTimeout", BindingFlags.NonPublic | BindingFlags.Static);

		Assert.Equal(expected, (int)resolve.Invoke(null, [platform, connectionTimeout]));
	}
}
