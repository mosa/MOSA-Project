// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM32.Transforms.BaseIR;
using Xunit;

namespace Mosa.Compiler.ARM32.xUnit;

public class Arm32IndirectCallTests
{
	[Theory]
	[InlineData(0, 0xE12FFF30u)]
	[InlineData(3, 0xE12FFF33u)]
	[InlineData(12, 0xE12FFF3Cu)]
	public void BranchLinkRegisterEncodesAllRegisterBits(int index, uint expected)
	{
		var register = new Architecture().RegisterSet[index];
		var operand = new PhysicalRegisters(true).Allocate32(register);
		var node = new Node(BranchLinkRegister.Instance) { Operand1 = operand };

		Assert.Equal(expected, ArmEncodingTestHelper.EmitWord(node));
		Assert.True(node.Instruction.IsCall);
	}

	[Fact]
	public void IndirectCallLowersToSingleBranchLinkInstruction()
	{
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		var address = new VirtualRegisters(true).Allocate32();
		context.SetInstruction(IR.CallDirect, null, address);

		CallDirect.Instance.Transform(context, new Transform());

		Assert.Same(BranchLinkRegister.Instance, context.Instruction);
		Assert.Same(address, context.Operand1);
		Assert.True(context.Node.Next.IsBlockEndInstruction);
	}

	[Fact]
	public void DirectSymbolCallStillUsesBranchLink()
	{
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		var target = Operand.CreateLabel("Target", true);
		context.SetInstruction(IR.CallDirect, null, target);

		CallDirect.Instance.Transform(context, new Transform());

		Assert.Same(ARM32.Bl, context.Instruction);
		Assert.Same(target, context.Operand1);
		Assert.True(context.Node.Next.IsBlockEndInstruction);
	}
}
