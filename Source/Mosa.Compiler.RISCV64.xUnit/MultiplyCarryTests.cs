// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.RISCV64.Transforms.BaseIR;
using Xunit;
using RV = Mosa.Compiler.RISCV64.RISCV64;

namespace Mosa.Compiler.RISCV64.xUnit;

public sealed class MultiplyCarryTests
{
	[Fact]
	public void MultiplyCarry32_UsesFullUnsignedProductHighHalf()
	{
		var (nodes, result, carry) = Lower(true);
		Assert.Equal(8, nodes.Count);
		Assert.Same(RV.Slli, nodes[0].Instruction);
		Assert.Same(RV.Srli, nodes[1].Instruction);
		Assert.Same(RV.Slli, nodes[2].Instruction);
		Assert.Same(RV.Srli, nodes[3].Instruction);
		Assert.Same(RV.Mul, nodes[4].Instruction);
		Assert.Same(RV.Mulw, nodes[5].Instruction);
		Assert.Same(result, nodes[5].Result);
		Assert.Same(RV.Srli, nodes[6].Instruction);
		Assert.Equal(32UL, nodes[6].Operand2.ConstantUnsigned64);
		Assert.Same(RV.Sltu, nodes[7].Instruction);
		Assert.Same(carry, nodes[7].Result);
	}

	[Fact]
	public void MultiplyCarry64_UsesUnsignedHighProductAsCarry()
	{
		var (nodes, result, carry) = Lower(false);
		Assert.Equal(3, nodes.Count);
		Assert.Same(RV.Mul, nodes[0].Instruction);
		Assert.Same(result, nodes[0].Result);
		Assert.Same(RV.Mulhu, nodes[1].Instruction);
		Assert.Same(RV.Sltu, nodes[2].Instruction);
		Assert.Same(carry, nodes[2].Result);
		Assert.Same(nodes[1].Result, nodes[2].Operand2);
	}

	private static (List<Node> Nodes, Operand Result, Operand Carry) Lower(bool is32Bit)
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		var result = registers.Allocate(is32Bit ? PrimitiveType.Int32 : PrimitiveType.Int64);
		var carry = registers.Allocate32();
		var left = registers.Allocate(is32Bit ? PrimitiveType.Int32 : PrimitiveType.Int64);
		var right = registers.Allocate(is32Bit ? PrimitiveType.Int32 : PrimitiveType.Int64);
		var source = is32Bit ? IR.MulCarryOut32 : IR.MulCarryOut64;
		context.SetInstruction2(source, result, carry, left, right, null);
		new MultiplyCarryTransform(source, is32Bit).Transform(context, transform);

		var nodes = new List<Node>();
		for (var node = block.First; !node.IsBlockEndInstruction; node = node.Next)
			if (!node.IsEmptyOrNop && node.Instruction != null && node.Operand1 != null)
				nodes.Add(node);
		return (nodes, result, carry);
	}
}
