// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Stages;
using Mosa.Compiler.RISCV64.Transforms.BaseIR;

namespace Mosa.Compiler.RISCV64.Stages;

public sealed class IRTransformStage : BaseTransformStage
{
	public override string Name => "RISCV64." + GetType().Name;

	public IRTransformStage()
	{
		AddTranforms(IntegerTransforms.List);
		AddTranforms(FloatingPointTransforms.List);
	}
}
