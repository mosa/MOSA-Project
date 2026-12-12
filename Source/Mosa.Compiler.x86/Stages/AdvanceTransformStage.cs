// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.x86.Transforms.BaseIR;
using Mosa.Compiler.x86.Transforms.FloatingPoint;

namespace Mosa.Compiler.x86.Stages;

/// <summary>
/// X86 Advance IR Transformation Stage
/// </summary>
/// <seealso cref="Mosa.Compiler.Framework.Stages.BaseTransformStage" />
public sealed class AdvanceTransformStage : Framework.Stages.BaseTransformStage
{
	public override string Name => "x86." + GetType().Name;

	public AdvanceTransformStage()
		: base()
	{
		//AddTranform(Deadcode.Instance);
		AddTranform(ConvertU32ToR4.Instance);
		AddTranform(ConvertU32ToR8.Instance);
		AddTranform(ConvertU64ToR8.Instance);
		AddTranform(ConvertI64ToR8.Instance);
	}
}
