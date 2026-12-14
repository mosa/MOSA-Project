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
				if ((node.Instruction != ARM32.Ldr32 && node.Instruction != ARM32.Str32) || node.OperandCount < 2)
					continue;

				var offset = node.Operand2;
				if (offset == null || !offset.IsLocalStack)
					continue;

				var stackOffset = offset.ConstantSigned32;
				if (!ARMHelper.CalculateAddressOffset(stackOffset, 12, out var magnitude, out var upDirection))
					throw new CompilerException($"ARM32 stack offset is out of range: {stackOffset}");

				node.Operand2 = Operand.CreateConstant32(magnitude);
				node.Options = upDirection ? InstructionOption.UpDirection : InstructionOption.None;
			}
		}
	}
}
