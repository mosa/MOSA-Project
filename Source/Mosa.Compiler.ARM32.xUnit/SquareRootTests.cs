// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM32.Instructions;
using Xunit;

namespace Mosa.Compiler.ARM32.xUnit;

public class SquareRootTests
{
	[Fact]
	public void EncodesDoublePrecisionSourceAndDestinationRegisters()
	{
		var registers = new PhysicalRegisters(true);
		var result = registers.AllocateR8(CPURegister.d3);
		var input = registers.AllocateR8(CPURegister.d7);
		var node = new Node(SquareRoot.Instance, result, input);

		Assert.Equal(0xEEB13BC7u, EncodingTestHelper.EmitWord(node));
	}
}
