// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.x86.Transforms.Optimizations.Auto;
using Mosa.Compiler.x86.Transforms.Optimizations.Manual;
using Specific = Mosa.Compiler.x86.Transforms.Optimizations.Auto.Specific;

namespace Mosa.Compiler.x86.Stages;

/// <summary>
/// X86 Optimization Stage
/// </summary>
/// <seealso cref="Mosa.Compiler.Framework.Stages.BaseTransformStage" />
public sealed class OptimizationStage : Framework.Stages.BaseTransformStage
{
	protected override bool AllowTransformHooks => true;

	public override string Name => "x86." + GetType().Name;

	public OptimizationStage(bool legacySupport)
		: base()
	{
		foreach (var transform in AutoTransforms.List)
		{
			if (legacySupport && (transform == Specific.Shl32ToShlx32.Instance
				|| transform == Specific.Shr32ToShrx32.Instance
				|| transform == Specific.Sar32ToSarx32.Instance))
				continue;

			AddTranform(transform);
		}
		AddTranforms(ManualTransforms.List);
	}
}
