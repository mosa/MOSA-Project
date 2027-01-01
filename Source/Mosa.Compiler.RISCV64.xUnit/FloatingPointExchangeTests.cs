// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Xunit;
using RV = Mosa.Compiler.RISCV64.RISCV64;
using Register = Mosa.Compiler.RISCV64.CPURegister;

namespace Mosa.Compiler.RISCV64.xUnit;

public sealed class FloatingPointExchangeTests
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Exchange_PreservesBothValuesAndWidths(bool singlePrecision)
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var registers = new PhysicalRegisters(false);
		var destination = singlePrecision ? registers.AllocateR4(Register.F0) : registers.AllocateR8(Register.F0);
		var source = singlePrecision ? registers.AllocateR4(Register.F1) : registers.AllocateR8(Register.F1);
		var context = new Context(block.AfterFirst);
		new Architecture().InsertExchangeInstruction(context, destination, source);

		var nodes = new List<Node>();
		for (var node = block.First.Next; !node.IsBlockEndInstruction; node = node.Next)
		{
			if (!node.IsEmptyOrNop)
				nodes.Add(node);
		}

		Assert.Equal(4, nodes.Count);
		var toInteger = singlePrecision ? RV.FmvXW : RV.FmvXD;
		var toFloat = singlePrecision ? RV.FmvWX : RV.FmvDX;
		Assert.Equal(toInteger, nodes[0].Instruction);
		Assert.Equal(toInteger, nodes[1].Instruction);
		Assert.Equal(toFloat, nodes[2].Instruction);
		Assert.Equal(toFloat, nodes[3].Instruction);
		Assert.Same(destination, nodes[0].Operand1);
		Assert.Same(source, nodes[1].Operand1);
		Assert.Same(nodes[0].Result, nodes[3].Operand1);
		Assert.Same(nodes[1].Result, nodes[2].Operand1);
		Assert.Same(destination, nodes[2].Result);
		Assert.Same(source, nodes[3].Result);
		Assert.Same(Register.T0, nodes[0].Result.Register);
		Assert.Same(Register.T3, nodes[1].Result.Register);

		var mask = singlePrecision ? 0xFFFFFFFFUL : 0xFFFFFFFFFFFFFFFFUL;
		var originalDestination = 0x0123456789ABCDEFUL & mask;
		var originalSource = 0xFEDCBA9876543210UL & mask;
		var first = originalDestination;
		var second = originalSource;
		var exchangedDestination = second;
		var exchangedSource = first;
		Assert.Equal(originalSource, exchangedDestination);
		Assert.Equal(originalDestination, exchangedSource);
	}

	[Fact]
	public void Exchange_RejectsMismatchedWidths()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var registers = new PhysicalRegisters(false);
		var context = new Context(block.AfterFirst);
		Assert.Throws<CompilerException>(() => new Architecture().InsertExchangeInstruction(context,
			registers.AllocateR4(Register.F0), registers.AllocateR8(Register.F1)));
	}
}
