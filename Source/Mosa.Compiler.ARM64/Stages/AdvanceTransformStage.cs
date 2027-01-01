// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Transforms.Optimizations.Manual.Propagate;

namespace Mosa.Compiler.ARM64.Stages;

/// <summary>
/// ARM64 advance IR transformation stage
/// </summary>
public sealed class AdvanceTransformStage : Compiler.Framework.Stages.BaseTransformStage
{
	public override string Name => "ARM64." + GetType().Name;

	public AdvanceTransformStage()
		: base()
	{
		AddTranform(Move32PropagateConstant.Instance);
		AddTranform(Move64PropagateConstant.Instance);
		AddTranform(MoveObjectPropagateConstant.Instance);
		AddTranform(MoveManagedPointerPropagateConstant.Instance);
	}
}
