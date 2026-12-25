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
					throw new CompilerException($"ARM32 stack offset is out of range: {stackOffset}");

				node.Operand2 = Operand.CreateConstant32(magnitude);
				node.IsUpDirection = upDirection;
			}
		}
	}
}
