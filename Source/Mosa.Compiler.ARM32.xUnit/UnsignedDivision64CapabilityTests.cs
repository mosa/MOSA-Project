// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Compiler.ARM32.xUnit;

public sealed class UnsignedDivision64CapabilityTests
{
	[Fact]
	public void Arm32DoesNotAdvertiseUnsupportedMultiplyHigh64()
	{
		Assert.False(new Architecture().SupportsUnsignedMultiplyHigh64);
	}
}
