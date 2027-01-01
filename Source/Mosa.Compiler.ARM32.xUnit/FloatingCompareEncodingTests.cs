// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;
using A32 = Mosa.Compiler.ARM32.ARM32;

namespace Mosa.Compiler.ARM32.xUnit;

public class FloatingCompareEncodingTests
{
	[Fact]
	public void CompareWithZeroEncodesSingleAndDoublePrecision()
	{
		var registers = new PhysicalRegisters(true);
		var single = registers.AllocateR4(CPURegister.d3);
		var doubleValue = registers.AllocateR8(CPURegister.d3);

		Assert.Equal(0xEEB53A40u, EncodingTestHelper.EmitWord(new Node(A32.VCmp) { Operand1 = single, Operand2 = Operand.Constant32_0 }));
		Assert.Equal(0xEEB53B40u, EncodingTestHelper.EmitWord(new Node(A32.VCmp) { Operand1 = doubleValue, Operand2 = Operand.Constant32_0 }));
	}

	[Fact]
	public void CompareRegistersRetainsRegisterEncoding()
	{
		var registers = new PhysicalRegisters(true);
		var left = registers.AllocateR8(CPURegister.d3);
		var right = registers.AllocateR8(CPURegister.d7);

		Assert.Equal(0xEEB43B47u, EncodingTestHelper.EmitWord(new Node(A32.VCmp) { Operand1 = left, Operand2 = right }));
	}
}
