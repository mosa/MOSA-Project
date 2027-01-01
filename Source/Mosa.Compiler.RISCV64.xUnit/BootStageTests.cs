// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.RISCV64.CompilerStages;
using Xunit;
using RV = Mosa.Compiler.RISCV64.RISCV64;
using Register = Mosa.Compiler.RISCV64.CPURegister;

namespace Mosa.Compiler.RISCV64.xUnit;

public sealed class BootStageTests
{
	[Fact]
	public void InitializationPrologue_CreatesTerminalFrameAndArgument()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var registers = new PhysicalRegisters(false);
		RISCV64BootStage.EmitInitializationPrologue(block, registers, 0x1000);

		var instructions = new List<BaseInstruction>();
		for (var node = block.First.Next; !node.IsBlockEndInstruction; node = node.Next)
			if (!node.IsEmptyOrNop)
				instructions.Add(node.Instruction);

		Assert.Equal(
		[
			RV.Addi, RV.Slli, RV.Csrrs,
			RV.Addi, RV.Slli, RV.Addi, RV.Sd, RV.Sd, RV.Addi, RV.Addi, RV.Sd,
		], instructions);

		var nodes = new List<Node>();
		for (var node = block.First.Next; !node.IsBlockEndInstruction; node = node.Next)
			if (!node.IsEmptyOrNop)
				nodes.Add(node);

		Assert.Equal(Register.Zero, nodes[2].Result.Register);
		Assert.Equal(Register.T0, nodes[2].Operand1.Register);
		Assert.Equal(0x100UL, nodes[2].Operand2.ConstantUnsigned64);
		Assert.Equal(-576, nodes[5].Operand2.ConstantSigned64);
		Assert.Equal(Register.SP, nodes[6].Operand1.Register);
		Assert.Equal(0ul, nodes[6].Operand2.ConstantUnsigned64);
		Assert.Equal(Register.Zero, nodes[6].Operand3.Register);
		Assert.Equal(8ul, nodes[7].Operand2.ConstantUnsigned64);
		Assert.Equal(Register.Zero, nodes[7].Operand3.Register);
		Assert.Equal(Register.S0, nodes[8].Result.Register);
		Assert.Equal(Register.SP, nodes[8].Operand1.Register);
		Assert.Equal(-16, nodes[9].Operand2.ConstantSigned64);
		Assert.Equal(Register.S0, nodes[10].Operand3.Register);
	}
}
