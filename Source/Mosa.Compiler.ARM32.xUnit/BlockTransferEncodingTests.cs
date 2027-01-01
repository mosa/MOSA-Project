// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM32;
using Xunit;
using A32 = Mosa.Compiler.ARM32.ARM32;

namespace Mosa.Compiler.ARM32.xUnit;

public class BlockTransferEncodingTests
{
	[Fact]
	public void LdmEncodesIndependentStatusAndRegisterListOperands()
	{
		var registers = new PhysicalRegisters(true);
		var baseRegister = registers.Allocate32(CPURegister.R4);
		var node = new Node(A32.Ldm)
		{
			Operand1 = baseRegister,
			Operand2 = Operand.Constant32_1,
			Operand3 = Operand.CreateConstant32(0xA105),
			ConditionCode = ConditionCode.Always,
			IsUpDirection = true,
			IsWriteback = true
		};

		Assert.Equal(0xE8F4A105u, EncodingTestHelper.EmitWord(node));
		node.Operand2 = Operand.Constant32_0;
		Assert.Equal(0xE8B4A105u, EncodingTestHelper.EmitWord(node));
		node.Operand3 = Operand.CreateConstant32(0x0005);
		Assert.Equal(0xE8B40005u, EncodingTestHelper.EmitWord(node));
	}
}
