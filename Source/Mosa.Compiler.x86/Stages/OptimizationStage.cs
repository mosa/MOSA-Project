// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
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

	public OptimizationStage()
		: base()
	{
		foreach (var transform in AutoTransforms.List)
		{
			AddTranform(transform.RequireFeatures(GetRequiredFeatures(transform)));
		}
		AddTranforms(ManualTransforms.List);
	}

	private static CpuFeature GetRequiredFeatures(BaseTransform transform)
	{
		if (transform is Specific.Shl32ToShlx32 or Specific.Shr32ToShrx32 or Specific.Sar32ToSarx32)
			return CpuFeature.Bmi2;

		if (transform is Specific.And32Add32ToBlsr32 or Specific.And32Add32ToBlsr32_v1 or Specific.And32Add32ToBlsr32_v2 or Specific.And32Add32ToBlsr32_v3
			or Specific.And32Neg32ToBlsi32 or Specific.And32Neg32ToBlsi32_v1
			or Specific.And32Sub32ToBlsr32 or Specific.And32Sub32ToBlsr32_v1
			or Specific.And32Not32ToAndN32 or Specific.And32Not32ToAndN32_v1)
			return CpuFeature.Bmi1;

		return CpuFeature.None;
	}
}
