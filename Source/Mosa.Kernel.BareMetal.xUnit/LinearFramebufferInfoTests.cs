// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public sealed class LinearFramebufferInfoTests
{
	[Fact]
	public void ValidXrgbGeometry_AllowsPaddingAndComputesBoundedSize()
	{
		var info = new LinearFramebufferInfo(new Pointer(0x1000), 3, 2, 16);
		Assert.True(info.IsValid());
		Assert.Equal(32UL, info.Size);
		Assert.Equal(16, info.RedShift);
		Assert.Equal(8, info.GreenShift);
		Assert.Equal(0, info.BlueShift);
	}

	[Fact]
	public void InvalidGeometry_RejectsNullOverflowAndUnsupportedFormats()
	{
		Assert.False(default(LinearFramebufferInfo).IsValid());
		Assert.False(new LinearFramebufferInfo(new Pointer(0x1000), 0, 2, 16).IsValid());
		Assert.True(new LinearFramebufferInfo(new Pointer(0x1000), 3, 2, 12).IsValid());
		Assert.False(new LinearFramebufferInfo(new Pointer(0x1000), 3, 2, 11).IsValid());
		Assert.False(new LinearFramebufferInfo(new Pointer(0x1000), 16385, 2, 65540).IsValid());
		Assert.True(new LinearFramebufferInfo(new Pointer(ulong.MaxValue - 32), 3, 2, 16).IsValid());
		Assert.True(new LinearFramebufferInfo(new Pointer(ulong.MaxValue - 31), 3, 2, 16).IsValid());
		Assert.False(new LinearFramebufferInfo(new Pointer(ulong.MaxValue - 30), 3, 2, 16).IsValid());
		Assert.True(new LinearFramebufferInfo(new Pointer(ulong.MaxValue - 3), 1, 1, 4).IsValid());
		Assert.False(new LinearFramebufferInfo(new Pointer(ulong.MaxValue - 2), 1, 1, 4).IsValid());
		Assert.False(new LinearFramebufferInfo(new Pointer(ulong.MaxValue), 1, 1, 4).IsValid());
		Assert.False(new LinearFramebufferInfo(new Pointer(0x1000), 3, 2, 16, 0, 8, 16).IsValid());
		Assert.False(new LinearFramebufferInfo(new Pointer(0x1000), 16384, 16384, uint.MaxValue).IsValid());
	}
}
