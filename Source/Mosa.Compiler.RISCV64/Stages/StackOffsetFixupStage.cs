// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Stages;

namespace Mosa.Compiler.RISCV64.Stages;

public sealed class StackOffsetFixupStage : BaseMethodCompilerStage
{
	protected override void Run()
	{
		foreach (var block in BasicBlocks)
		{
			for (var node = block.First; !node.IsBlockEndInstruction; node = node.Next)
			{
				if (node.IsEmptyOrNop || !RequiresOffsetFixup(node.Instruction))
					continue;
				var offset = node.Operand2;
				if (offset == null || !offset.IsOnStack && !offset.IsResolvedConstant)
					continue;
				if (!offset.IsResolved)
					throw new CompilerException($"Unresolved RISC-V stack offset: {node}");
				var signed = RISCV64Instruction.SignedConstant(offset);
				if (signed is >= -2048 and <= 2047)
					continue;
				LegalizeLargeOffset(node, signed);
			}
		}
	}

	private static bool RequiresOffsetFixup(BaseInstruction instruction)
	{
		return instruction == RISCV64.Addi
			|| instruction == RISCV64.Lb || instruction == RISCV64.Lh || instruction == RISCV64.Lw || instruction == RISCV64.Ld
			|| instruction == RISCV64.Lbu || instruction == RISCV64.Lhu || instruction == RISCV64.Lwu
			|| instruction == RISCV64.MmioLoad8 || instruction == RISCV64.MmioLoad16 || instruction == RISCV64.MmioLoad32
			|| instruction == RISCV64.Sb || instruction == RISCV64.Sh || instruction == RISCV64.Sw || instruction == RISCV64.Sd
			|| instruction == RISCV64.MmioStore8 || instruction == RISCV64.MmioStore16 || instruction == RISCV64.MmioStore32
			|| instruction == RISCV64.Flw || instruction == RISCV64.Fld
			|| instruction == RISCV64.Fsw || instruction == RISCV64.Fsd;
	}

	internal void LegalizeLargeOffset(Node node, long signed)
	{
		var baseOperand = node.Operand1;
		if (!baseOperand.IsPhysicalRegister || baseOperand.Register != Architecture.StackFrameRegister && baseOperand.Register != Architecture.StackPointerRegister)
			throw new CompilerException($"RISC-V large stack offset requires an FP or SP base: {node}");
		var scratchRegister = Architecture.IntegerScratchRegister;
		foreach (var result in node.Results)
			EnsureScratchIsUnused(result, scratchRegister, node);
		foreach (var operand in node.Operands)
			EnsureScratchIsUnused(operand, scratchRegister, node);

		var stackSlot = node.Operand2;
		var scratch = MethodCompiler.PhysicalRegisters.Allocate64(scratchRegister);
		var context = new Context(node).InsertBefore();
		new Architecture().InsertMoveInstruction(context, scratch, Operand.CreateConstant64((ulong)signed));
		context.AppendInstruction(RISCV64.Add, scratch, baseOperand, scratch);
		context.Node.RetainStackSlot(stackSlot);
		node.RetainStackSlot(stackSlot);
		node.Operand1 = scratch;
		node.Operand2 = Operand.Constant64_0;
	}

	private static void EnsureScratchIsUnused(Operand operand, PhysicalRegister scratchRegister, Node node)
	{
		if (operand != null && operand.IsPhysicalRegister && operand.Register == scratchRegister)
			throw new CompilerException($"RISC-V stack scratch register conflicts with memory operand: {node}");
	}
}
