// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM32;
using Xunit;

namespace Mosa.Compiler.ARM32.xUnit;

public class Arm32SquareRootTests
{
	[Fact]
	public void EncodesDoublePrecisionSourceAndDestinationRegisters()
	{
		var registers = new PhysicalRegisters(true);
		var result = registers.AllocateR8(CPURegister.d3);
		var input = registers.AllocateR8(CPURegister.d7);
		var node = new Node(SquareRootDouble.Instance, result, input);

		Assert.Equal(0xEEB13BC7u, ArmEncodingTestHelper.EmitWord(node));
	}
}
