// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Stages;
using Mosa.Compiler.RISCV64.Transforms.BaseIR;

namespace Mosa.Compiler.RISCV64.Stages;

/// <summary>Lowers operations that require a runtime helper before common call lowering.</summary>
public sealed class RuntimeCallStage : BaseTransformStage
{
	public override string Name => "RISCV64." + GetType().Name;

	public RuntimeCallStage() : base(1)
	{
		AddTranforms(
		[
			new FloatingPointRemainderTransform(IR.RemR4, "RemR4"),
			new FloatingPointRemainderTransform(IR.RemR8, "RemR8"),
		]);
	}
}
