// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.x64.Transforms.AddressMode;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public class FloatingPointSubtractionAddressModeTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ConversionCopiesFirstOperandWithMatchingFloatingPointMove(bool isDouble)
	{
		var registers = new VirtualRegisters(false);
		var result = isDouble ? registers.AllocateR8() : registers.AllocateR4();
		var left = isDouble ? registers.AllocateR8() : registers.AllocateR4();
		var right = isDouble ? registers.AllocateR8() : registers.AllocateR4();
		var node = new BasicBlocks().CreateBlock().AfterFirst;
		var subtract = isDouble ? X64.Subsd : X64.Subss;
		node.SetInstruction(subtract, result, left, right);
		var lowering = isDouble ? (BaseAddressModeTransform)Subsd.Instance : Subss.Instance;

		lowering.Transform(new Context(node), new Transform());

		Assert.Same(isDouble ? X64.Movsd : X64.Movss, node.Previous.Instruction);
		Assert.Same(left, node.Previous.Operand1);
		Assert.Same(result, node.Previous.Result);
		Assert.Same(subtract, node.Instruction);
		Assert.Same(result, node.Result);
		Assert.Same(result, node.Operand1);
		Assert.Same(right, node.Operand2);
	}
}
