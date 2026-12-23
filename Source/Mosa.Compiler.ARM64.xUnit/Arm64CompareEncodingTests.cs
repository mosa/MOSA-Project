// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;
using A64 = Mosa.Compiler.ARM64.ARM64;
using A64Register = Mosa.Compiler.ARM64.CPURegister;

namespace Mosa.Compiler.ARM64.xUnit;

public sealed class Arm64CompareEncodingTests
{
	[Theory]
	[InlineData(ConditionCode.Equal, 0x1A9F17E0u)]
	[InlineData(ConditionCode.NotEqual, 0x1A9F07E0u)]
	public void CSet32_MatchesAssemblerEncoding(ConditionCode condition, uint expected)
	{
		var registers = new PhysicalRegisters(false);
		var result = registers.Allocate32(A64Register.R0);
		var node = new Node(A64.CSet32, result) { ConditionCode = condition };

		Assert.Equal(expected, Arm64FloatingPointEncodingTests.EmitWord(node));
	}
}
