// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.x64.Transforms.Optimizations.Auto;
using Mosa.Compiler.x64.Transforms.Optimizations.Manual;
using Specific = Mosa.Compiler.x64.Transforms.Optimizations.Auto.Specific;

namespace Mosa.Compiler.x64.Stages;

/// <summary>
/// x64 Optimization Stage
/// </summary>
/// <seealso cref="Mosa.Compiler.Framework.Stages.BaseTransformStage" />
public sealed class OptimizationStage : Compiler.Framework.Stages.BaseTransformStage
{
	protected override bool AllowTransformHooks => true;

	public override string Name => "x64." + GetType().Name;

	public OptimizationStage(bool legacySupport = false)
		: base()
	{
		foreach (var transform in AutoTransforms.List)
		{
			if (legacySupport && (transform == Specific.Shl32ToShlx32.Instance
				|| transform == Specific.Shl64ToShlx64.Instance
				|| transform == Specific.Shr32ToShrx32.Instance
				|| transform == Specific.Shr64ToShrx64.Instance
				|| transform == Specific.Sar32ToSarx32.Instance
				|| transform == Specific.Sar64ToSarx64.Instance))
				continue;

			AddTranform(transform);
		}

		AddTranforms(ManualTransforms.List);
	}
}
