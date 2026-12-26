// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;
using A32 = Mosa.Compiler.ARM32.ARM32;

namespace Mosa.Compiler.ARM32.xUnit;

public class CommutativityTests
{
	[Fact]
	public void OrderDependentAndNonBinaryInstructionsAreNotCommutative()
	{
		var instructions = new[]
		{
			A32.Cmp, A32.VCmp, A32.VSub, A32.VDiv,
			A32.AdcRegShift, A32.AddRegShift, A32.AndRegShift, A32.CmnRegShift,
			A32.CmpRegShift, A32.EorRegShift, A32.TeqRegShift, A32.TstRegShift,
			A32.Mcr, A32.Mrc, A32.VMov, A32.VMov2FP, A32.VMov2S, A32.VMov2U,
			A32.VMrs, A32.VMrs_APSR, A32.VMsr
		};

		Assert.All(instructions, instruction => Assert.False(instruction.IsCommutative));
	}

	[Fact]
	public void BinaryCommutativeInstructionsRemainCommutative()
	{
		var instructions = new[]
		{
			A32.Adc, A32.Add, A32.And, A32.Cmn, A32.Eor,
			A32.Orr, A32.Teq, A32.Tst, A32.VAdd, A32.VMul
		};

		Assert.All(instructions, instruction => Assert.True(instruction.IsCommutative));
	}
}
