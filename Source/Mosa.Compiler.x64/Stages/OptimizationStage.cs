// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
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

	public OptimizationStage()
		: base()
	{
		foreach (var transform in AutoTransforms.List)
		{
			if (transform == Specific.Shl32ToShlx32.Instance
				|| transform == Specific.Shl64ToShlx64.Instance
				|| transform == Specific.Shr32ToShrx32.Instance
				|| transform == Specific.Shr64ToShrx64.Instance
				|| transform == Specific.Sar32ToSarx32.Instance
				|| transform == Specific.Sar64ToSarx64.Instance)
				transform.RequireFeatures(CpuFeature.Bmi2);

			if (transform is Specific.And32Neg32ToBlsi32 or Specific.And32Neg32ToBlsi32_v1
				or Specific.And64Neg64ToBlsi64 or Specific.And64Neg64ToBlsi64_v1
				or Specific.And32Not32ToAndN32 or Specific.And32Not32ToAndN32_v1
				or Specific.And64Not64ToAndN64 or Specific.And64Not64ToAndN64_v1
				or Specific.And32Sub32ToBlsr32 or Specific.And32Sub32ToBlsr32_v1
				or Specific.And64Sub64ToBlsr64 or Specific.And64Sub64ToBlsr64_v1
				or Specific.And32Add32ToBlsr32 or Specific.And32Add32ToBlsr32_v1 or Specific.And32Add32ToBlsr32_v2 or Specific.And32Add32ToBlsr32_v3
				or Specific.And64Add64ToBlsr64 or Specific.And64Add64ToBlsr64_v1 or Specific.And64Add64ToBlsr64_v2 or Specific.And64Add64ToBlsr64_v3)
				transform.RequireFeatures(CpuFeature.Bmi1);

			AddTranform(transform);
		}

		AddTranforms(ManualTransforms.List);
	}
}
