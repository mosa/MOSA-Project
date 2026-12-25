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
}
