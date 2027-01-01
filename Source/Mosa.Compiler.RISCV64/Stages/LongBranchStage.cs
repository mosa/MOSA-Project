// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Stages;

namespace Mosa.Compiler.RISCV64.Stages;

public sealed class LongBranchStage : BaseMethodCompilerStage
{
	protected override void Run()
	{
		Expand(BasicBlocks);
	}

	public static void Expand(BasicBlocks blocks)
	{
		while (true)
		{
			var offsets = Layout(blocks);
			var expanded = false;

			for (var blockIndex = 0; blockIndex < blocks.Count; blockIndex++)
			{
				var block = blocks[blockIndex];
				for (var node = block.First.Next; !node.IsBlockEndInstruction; node = node.Next)
				{
					if (node.IsEmptyOrNop || node.BranchTargetsCount == 0 || !IsConditionalBranch(node.Instruction))
						continue;

					var target = node.BranchTarget1;
					var displacement = BlockOffset(blocks, offsets, target) - offsets[node];
					if (displacement is >= -4096 and <= 4092)
						continue;
					if ((displacement & 3) != 0)
						throw new CompilerException($"RISC-V branch target is not four-byte aligned: {node}");
					if (blockIndex + 1 >= blocks.Count)
						throw new CompilerException($"RISC-V long conditional branch has no fall-through block: {node}");

					var fallThrough = GetFallThrough(blocks[blockIndex + 1], node);
					ExpandConditional(fallThrough, node);
					expanded = true;
				}
			}

			if (expanded)
				continue;

			foreach (var block in blocks)
			{
				for (var node = block.First.Next; !node.IsBlockEndInstruction; node = node.Next)
				{
					if (node.IsEmptyOrNop || node.Instruction != RISCV64.J || node.BranchTargetsCount == 0)
						continue;
					var displacement = BlockOffset(blocks, offsets, node.BranchTarget1) - offsets[node];
					if (displacement is >= -1048576 and <= 1048572)
						continue;
					ExpandJump(node);
					expanded = true;
				}
			}

			if (!expanded)
				return;
		}
	}

	private static Dictionary<Node, int> Layout(BasicBlocks blocks)
	{
		// Every current RISC-V instruction is four bytes except fixed two-word Call/LoadAddress.
		// Keep this layout exact: expansion changes later branch displacements.
		var offsets = new Dictionary<Node, int>();
		var position = 0;
		foreach (var block in blocks)
		{
			offsets[block.First] = position;
			for (var node = block.First.Next; !node.IsBlockEndInstruction; node = node.Next)
			{
				offsets[node] = position;
				if (!node.IsEmptyOrNop)
					position += node.Instruction == RISCV64.Call || node.Instruction == RISCV64.LoadAddress ? 8 : 4;
			}
			offsets[block.Last] = position;
		}
		return offsets;
	}

	private static int BlockOffset(BasicBlocks blocks, Dictionary<Node, int> offsets, BasicBlock target)
	{
		if (!blocks.Contains(target))
			throw new CompilerException($"RISC-V local branch target is not in the method: {target}");
		return offsets[target.First];
	}

	private static BasicBlock GetFallThrough(BasicBlock nextBlock, Node node)
	{
		var next = node.Next;
		while (next != null && next.IsEmptyOrNop)
			next = next.Next;
		return next != null && !next.IsBlockEndInstruction && next.Instruction == RISCV64.J && next.BranchTargetsCount != 0
			? next.BranchTarget1
			: nextBlock;
	}

	private static void ExpandJump(Node node)
	{
		var target = node.BranchTarget1;
		var scratchRegister = CPURegister.T0;
		var scratch = new PhysicalRegisters(false).Allocate64(scratchRegister);
		var zero = new PhysicalRegisters(false).Allocate64(CPURegister.Zero);
		node.SetInstruction(RISCV64.LoadAddress, scratch, (Operand)null);
		node.AddBranchTarget(target);
		var context = new Context(node);
		context.AppendInstruction(RISCV64.Jalr, zero, scratch, Operand.Constant64_0);
	}

	private static bool IsConditionalBranch(BaseInstruction instruction)
	{
		return instruction == RISCV64.Beq || instruction == RISCV64.Bne
			|| instruction == RISCV64.Blt || instruction == RISCV64.Bge
			|| instruction == RISCV64.Bltu || instruction == RISCV64.Bgeu;
	}

	private static void ExpandConditional(BasicBlock fallThrough, Node node)
	{
		var target = node.BranchTarget1;
		var inverse = Inverse(node.Instruction);
		var left = node.Operand1;
		var right = node.Operand2;
		var context = new Context(node);
		context.SetInstruction(inverse, null, left, right, (Operand)null);
		context.AddBranchTarget(fallThrough);
		context.AppendInstruction(RISCV64.J, target);
	}

	private static BaseInstruction Inverse(BaseInstruction instruction)
	{
		if (instruction == RISCV64.Beq) return RISCV64.Bne;
		if (instruction == RISCV64.Bne) return RISCV64.Beq;
		if (instruction == RISCV64.Blt) return RISCV64.Bge;
		if (instruction == RISCV64.Bge) return RISCV64.Blt;
		if (instruction == RISCV64.Bltu) return RISCV64.Bgeu;
		if (instruction == RISCV64.Bgeu) return RISCV64.Bltu;
		throw new CompilerException($"Unsupported RISC-V conditional branch: {instruction}");
	}
}
