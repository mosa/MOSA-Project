// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Stages;

public sealed class StackOffsetFixupStage : BaseMethodCompilerStage
{
	protected override void Run()
	{
		if (HasPlatformInstructions)
			return;

		foreach (var block in BasicBlocks)
		{
			for (var node = block.First; !node.IsBlockEndInstruction; node = node.Next)
			{
				var instruction = node.Instruction;
				var bits = instruction == ARM32.Ldr16 || instruction == ARM32.LdrS16 || instruction == ARM32.LdrS8
					|| instruction == ARM32.Str16 || instruction == ARM32.StrS16 ? 8
					: instruction == ARM32.Ldr32 || instruction == ARM32.Ldr8 || instruction == ARM32.Str32
					|| instruction == ARM32.Str8 || instruction == ARM32.StrS8 ? 12 : 0;

				if (bits == 0 || node.OperandCount < 2)
					continue;

				var offset = node.Operand2;
				if (offset == null || !offset.IsLocalStack)
					continue;

				var stackOffset = offset.ConstantSigned32;
				if (!ARMHelper.CalculateAddressOffset(stackOffset, bits, out var magnitude, out var upDirection))
				{
					LegalizeLargeOffset(node, offset, stackOffset);
					continue;
				}

				node.Operand2 = Operand.CreateConstant32(magnitude);
				node.IsUpDirection = upDirection;
			}
		}
	}

	private void LegalizeLargeOffset(Node node, Operand stackSlot, int signedOffset)
	{
		var baseOperand = node.Operand1;
		var architecture = MethodCompiler.Architecture;
		if (!baseOperand.IsPhysicalRegister || (baseOperand.Register != architecture.StackFrameRegister && baseOperand.Register != architecture.StackPointerRegister))
			throw new CompilerException($"ARM32 large stack offset requires an FP or SP base: {node}");

		var scratchRegister = architecture.IntegerScratchRegister;
		if (scratchRegister == null)
			throw new CompilerException($"ARM32 large stack offset requires a reserved scratch register: {node}");
		for (var index = 0; index < node.ResultCount; index++)
			EnsureScratchIsUnused(node.GetResult(index), scratchRegister, node);
		for (var index = 0; index < node.OperandCount; index++)
			EnsureScratchIsUnused(node.GetOperand(index), scratchRegister, node);

		var scratch = MethodCompiler.PhysicalRegisters.Allocate32(scratchRegister);
		var magnitude = (uint)Math.Abs((long)signedOffset);
		var context = new Context(node).InsertBefore();
		context.SetInstruction(ARM32.Movw, scratch, Operand.CreateConstant32(magnitude & 0xFFFF));
		if ((magnitude >> 16) != 0)
		{
			context = context.InsertAfter();
			context.SetInstruction(ARM32.Movt, scratch, scratch, Operand.CreateConstant32(magnitude >> 16));
		}

		context = context.InsertAfter();
		context.SetInstruction(signedOffset >= 0 ? ARM32.Add : ARM32.Sub, scratch, baseOperand, scratch);
		context.Node.RetainStackSlot(stackSlot);
		node.RetainStackSlot(stackSlot);
		node.Operand1 = scratch;
		node.Operand2 = Operand.Constant32_0;
		node.IsUpDirection = true;
	}

	private static void EnsureScratchIsUnused(Operand operand, PhysicalRegister scratchRegister, Node node)
	{
		if (operand != null && operand.IsPhysicalRegister && operand.Register == scratchRegister)
			throw new CompilerException($"ARM32 stack scratch register conflicts with memory operand: {node}");
	}
}
