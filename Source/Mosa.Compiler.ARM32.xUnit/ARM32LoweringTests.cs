// Copyright (c) MOSA Project. Licensed under the New BSD License.

using ARM32Architecture = Mosa.Compiler.ARM32.ARM32;
using Mosa.Compiler.ARM32;
using Xunit;

namespace Mosa.Compiler.ARM32.xUnit;

public class ARM32LoweringTests
{
	[Theory]
	[InlineData(0u, 0u)]
	[InlineData(0xFFu, 0x0FFu)]
	[InlineData(0x80000000u, 0x102u)]
	[InlineData(0xF000000Fu, 0x2FFu)]
	public void CalculateRotatedImmediateValue_ProducesEncodableImmediate(uint value, uint expectedEncoding)
	{
		Assert.True(ARMHelper.CalculateRotatedImmediateValue(value, out var immediate, out _, out _));
		Assert.Equal(expectedEncoding, immediate);
	}

	[Fact]
	public void CalculateRotatedImmediateValue_RejectsUnencodableImmediate()
	{
		Assert.False(ARMHelper.CalculateRotatedImmediateValue(0x12345678, out var immediate, out var rotation, out var imm8));
		Assert.Equal(0u, immediate);
		Assert.Equal((byte)0, rotation);
		Assert.Equal((byte)0, imm8);
	}

	[Theory]
	[InlineData(4095, 12, true, 4095u, true)]
	[InlineData(4096, 12, false, 4096u, true)]
	[InlineData(-4095, 12, true, 4095u, false)]
	[InlineData(-4096, 12, false, 4096u, false)]
	[InlineData(255, 8, true, 255u, true)]
	[InlineData(256, 8, false, 256u, true)]
	[InlineData(-2147483648, 12, false, 2147483648u, false)]
	public void CalculateAddressOffset_UsesSignedMagnitudeAndImmediateRange(int offset, int immediateBits, bool expectedImmediate, uint expectedMagnitude, bool expectedUpDirection)
	{
		var isImmediate = ARMHelper.CalculateAddressOffset(offset, immediateBits, out var magnitude, out var upDirection);

		Assert.Equal(expectedImmediate, isImmediate);
		Assert.Equal(expectedMagnitude, magnitude);
		Assert.Equal(expectedUpDirection, upDirection);
	}

	[Fact]
	public void CalculateAddressOffset_RejectsInvalidImmediateWidth()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => ARMHelper.CalculateAddressOffset(0, 0, out _, out _));
	}

	[Fact]
	public void Movt_ConsumesTheRegisterDefinedByMovw()
	{
		var registers = new VirtualRegisters(true);
		var value = registers.Allocate32();
		var loadLow = new Node(ARM32Architecture.Movw, value, Operand.CreateConstant32(0x5678));
		var loadHigh = new Node(ARM32Architecture.Movt, value, value, Operand.CreateConstant32(0x1234));

		Assert.Same(value, loadLow.Result);
		Assert.Same(value, loadHigh.Operand1);
		Assert.Contains(loadLow, value.Definitions);
		Assert.Contains(loadHigh, value.Definitions);
		Assert.Contains(loadHigh, value.Uses);
	}
}
