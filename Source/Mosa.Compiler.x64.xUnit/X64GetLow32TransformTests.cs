// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.x64.Transforms.BaseIR;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class X64GetLow32TransformTests
{
	[Fact]
	public void RegisteredLoweringMovesTheLowRegisterBits()
	{
		Assert.Contains(GetLow32.Instance, IRTransforms.List);

		var registers = new VirtualRegisters(false);
		var result = registers.Allocate32();
		var input = registers.Allocate64();
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(IR.GetLow32, result, input);

		GetLow32.Instance.Transform(new Context(node), new Transform());

		Assert.Same(X64.Mov32, node.Instruction);
		Assert.Same(result, node.Result);
		Assert.Same(input, node.Operand1);
	}

	[Theory]
	[InlineData(0x1234567880000000ul, 0x80000000u)]
	[InlineData(0xFFFFFFFFFFFFFFFFul, 0xFFFFFFFFu)]
	[InlineData(0x123456780000007Bul, 123u)]
	public void ConstantInputsAreTruncatedTo32Bits(ulong input, uint expected)
	{
		var registers = new VirtualRegisters(false);
		var result = registers.Allocate32();
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		node.SetInstruction(IR.GetLow32, result, Operand.CreateConstant(input));

		GetLow32.Instance.Transform(new Context(node), new Transform());

		Assert.Same(X64.Mov32, node.Instruction);
		Assert.Same(result, node.Result);
		Assert.True(node.Operand1.IsResolvedConstant);
		Assert.Equal(expected, node.Operand1.ConstantUnsigned32);
		Assert.Equal((ulong)expected, node.Operand1.ConstantUnsigned64);
	}
}
