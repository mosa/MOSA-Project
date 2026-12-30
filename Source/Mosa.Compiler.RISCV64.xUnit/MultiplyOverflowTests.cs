// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework;
using Mosa.Compiler.RISCV64.Transforms.BaseIR;
using Xunit;
using RV = Mosa.Compiler.RISCV64.RISCV64;

namespace Mosa.Compiler.RISCV64.xUnit;

public sealed class MultiplyOverflowTests
{
	[Fact]
	public void MultiplyOverflow32_ComputesFullProductBeforeComparingHighHalves()
	{
		var (nodes, result, flag) = Lower(true);
		Assert.Equal(12, nodes.Count);
		Assert.Same(RV.Slli, nodes[0].Instruction);
		Assert.Same(RV.Srai, nodes[1].Instruction);
		Assert.Same(RV.Slli, nodes[2].Instruction);
		Assert.Same(RV.Srai, nodes[3].Instruction);
		Assert.Same(RV.Mul, nodes[4].Instruction);
		Assert.Same(RV.Mulw, nodes[5].Instruction);
		Assert.Same(result, nodes[5].Result);
		Assert.Same(RV.Srai, nodes[6].Instruction);
		Assert.Same(RV.Slli, nodes[7].Instruction);
		Assert.Same(RV.Srai, nodes[8].Instruction);
		Assert.Same(RV.Srai, nodes[9].Instruction);
		Assert.Same(RV.Xor, nodes[10].Instruction);
		Assert.Same(RV.Sltu, nodes[11].Instruction);
		Assert.Same(flag, nodes[11].Result);
	}

	[Fact]
	public void MultiplyOverflow64_ComparesMulhWithSignExtendedLowProduct()
	{
		var (nodes, result, flag) = Lower(false);
		Assert.Equal(5, nodes.Count);
		Assert.Same(RV.Mul, nodes[0].Instruction);
		Assert.Same(result, nodes[0].Result);
		Assert.Same(RV.Mulh, nodes[1].Instruction);
		Assert.Same(RV.Srai, nodes[2].Instruction);
		Assert.Same(RV.Xor, nodes[3].Instruction);
		Assert.Same(RV.Sltu, nodes[4].Instruction);
		Assert.Same(flag, nodes[4].Result);
	}

	private static (List<Node> Nodes, Operand Result, Operand Flag) Lower(bool is32Bit)
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block.AfterFirst);
		var registers = new VirtualRegisters(false);
		var transform = new Transform();
		typeof(Transform).GetProperty(nameof(Transform.VirtualRegisters)).SetValue(transform, registers);
		var result = registers.Allocate(is32Bit ? PrimitiveType.Int32 : PrimitiveType.Int64);
		var flag = registers.Allocate32();
		var left = registers.Allocate(is32Bit ? PrimitiveType.Int32 : PrimitiveType.Int64);
		var right = registers.Allocate(is32Bit ? PrimitiveType.Int32 : PrimitiveType.Int64);
		var source = is32Bit ? IR.MulOverflowOut32 : IR.MulOverflowOut64;
		context.SetInstruction2(source, result, flag, left, right, null);
		new MultiplyOverflowTransform(source, is32Bit).Transform(context, transform);

		var nodes = new List<Node>();
		for (var node = block.First; !node.IsBlockEndInstruction; node = node.Next)
			if (!node.IsEmptyOrNop && node.Instruction != null && node.Operand1 != null)
				nodes.Add(node);
		return (nodes, result, flag);
	}
}
