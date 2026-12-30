// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Stages;

namespace Mosa.Compiler.RISCV64.Stages;

public sealed class StackFrameAlignmentStage : BaseMethodCompilerStage
{
	protected override void Run()
	{
		if (HasPlatformInstructions)
			return;
		var size = MethodCompiler.StackSize;
		if (size > 0)
			throw new CompilerException($"Invalid RISC-V stack frame size: {size}");
		var alignedSize = Alignment.AlignUp((ulong)(-(long)size), Architecture.StackAlignment);
		if (alignedSize > int.MaxValue)
			throw new CompilerException($"RISC-V stack frame is too large: {size}");
		MethodCompiler.StackSize = -(int)alignedSize;
		MethodData.LocalMethodStackSize = (int)alignedSize;
		MethodCompiler.IsLocalStackFinalized = true;
	}
}
