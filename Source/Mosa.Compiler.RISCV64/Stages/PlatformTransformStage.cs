// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Stages;
using Mosa.Compiler.RISCV64.Transforms.Stack;

namespace Mosa.Compiler.RISCV64.Stages;

public sealed class PlatformTransformStage : BaseTransformStage
{
	public override string Name => "RISCV64." + GetType().Name;

	public PlatformTransformStage()
	{
		AddTranforms(StackTransforms.List);
	}
}
