// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Stages;
using Mosa.Compiler.x64.Transforms.Optimizations.Auto;
using Mosa.Compiler.x64.Transforms.Optimizations.Manual;
using Xunit;
using OptimizationStage = Mosa.Compiler.x64.Stages.OptimizationStage;

namespace Mosa.Compiler.x64.xUnit;

public class X64LegacyOptimizationTests
{
	[Fact]
	public void BmiOptimizationsDeclareTheirRequiredFeatures()
	{
		var all = AutoTransforms.List.Concat(ManualTransforms.List).ToArray();
		var bmi = all.Where(IsBmiOptimization).ToArray();
		var registered = GetTransforms(new OptimizationStage());

		Assert.Equal(28, bmi.Length);
		Assert.Equal(all.Length, registered.Length);
		Assert.All(all, transform => Assert.Contains(registered, item => ReferenceEquals(item, transform)));
		Assert.All(bmi, transform =>
		{
			var name = transform.GetType().Name;
			var feature = name.Contains("ToShlx") || name.Contains("ToShrx") || name.Contains("ToSarx")
				? CpuFeature.Bmi2 : CpuFeature.Bmi1;

			Assert.True(CpuFeatures.Contains(transform.EffectiveRequiredFeatures, feature), name);
		});
	}

	private static bool IsBmiOptimization(BaseTransform transform)
	{
		var name = transform.GetType().Name;

		return name.Contains("ToBlsr") || name.Contains("ToBlsi") || name.Contains("ToAndN")
			|| name.Contains("ToBextr") || name.Contains("ToShlx") || name.Contains("ToShrx")
			|| name.Contains("ToSarx");
	}

	private static BaseTransform[] GetTransforms(OptimizationStage stage)
	{
		var field = typeof(BaseTransformStage).GetField("transforms", BindingFlags.NonPublic | BindingFlags.Instance);
		var lists = (List<BaseTransform>[])field.GetValue(stage);

		return lists.Where(list => list != null).SelectMany(list => list).ToArray();
	}
}
