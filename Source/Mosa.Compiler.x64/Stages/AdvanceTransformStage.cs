// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.x64.Transforms.FloatingPoint;

namespace Mosa.Compiler.x64.Stages;

/// <summary>
/// X64 advance IR transformation stage
/// </summary>
public sealed class AdvanceTransformStage : Framework.Stages.BaseTransformStage
{
	public override string Name => "x64." + GetType().Name;

	public AdvanceTransformStage()
		: base()
	{
		AddTranform(ConvertU32ToR4.Instance);
		AddTranform(ConvertU32ToR8.Instance);
		AddTranform(ConvertU64ToR8.Instance);
	}
}
