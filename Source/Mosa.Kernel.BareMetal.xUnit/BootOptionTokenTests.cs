// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public sealed class BootOptionTokenTests
{
	[Theory]
	[InlineData(0)]
	[InlineData((byte)',')]
	[InlineData((byte)' ')]
	[InlineData((byte)'\t')]
	public void AcceptsBootOptionDelimiters(byte value) => Assert.True(BootOptionToken.IsDelimiter(value));

	[Theory]
	[InlineData((byte)'1')]
	[InlineData((byte)'=')]
	[InlineData((byte)'\r')]
	[InlineData((byte)'\n')]
	public void RejectsNonDelimiters(byte value) => Assert.False(BootOptionToken.IsDelimiter(value));
}
