// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class UnitTestPlatformValidationTests
{
	[Theory]
	[InlineData("x86")]
	[InlineData("x64")]
	[InlineData("arm32")]
	[InlineData("ARM64")]
	[InlineData("arm64")]
	public void AcceptsPlatformsWithBareMetalGuests(string platform)
	{
		UnitTestRunner.ValidatePlatform(new MosaSettings { Platform = platform });
	}

	[Fact]
	public void RejectsUnsupportedPlatforms()
	{
		var error = Assert.Throws<NotSupportedException>(() => UnitTestRunner.ValidatePlatform(new MosaSettings { Platform = "unsupported" }));

		Assert.Contains("platform 'unsupported' is not supported", error.Message);
	}

	[Theory]
	[InlineData("x86", UnitTestStatus.Pending)]
	[InlineData("X86", UnitTestStatus.Pending)]
	[InlineData("x64", UnitTestStatus.Skipped)]
	[InlineData("ARM32", UnitTestStatus.Skipped)]
	[InlineData("ARM64", UnitTestStatus.Skipped)]
	public void NullFaultRegressionRunsOnlyOnX86(string platform, UnitTestStatus expected)
	{
		var info = Assert.Single(UnitTestRunner.Discover("NullFaultTests.ReadAndWriteAreCaught"));
		var test = new UnitTest(info, null, platform);

		Assert.Equal("x86", info.UnitTestAttribute.Platform);
		Assert.False(info.Skip);
		Assert.True((bool)info.Expected);
		Assert.Equal(expected, test.Status);
	}

	[Theory]
	[InlineData("x86")]
	[InlineData("x64")]
	[InlineData("ARM32")]
	[InlineData("ARM64")]
	public void UnrestrictedTestsRemainEnabled(string platform)
	{
		var info = new UnitTestInfo { UnitTestAttribute = new Mosa.UnitTests.MosaUnitTestAttribute() };

		Assert.Equal(UnitTestStatus.Pending, new UnitTest(info, null, platform).Status);
		info.Skip = true;
		Assert.Equal(UnitTestStatus.Skipped, new UnitTest(info, null, platform).Status);
	}
}
