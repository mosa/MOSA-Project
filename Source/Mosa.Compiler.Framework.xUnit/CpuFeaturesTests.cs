// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class CpuFeaturesTests
{
	[Theory]
	[InlineData("Core2", CpuFeature.Sse41)]
	[InlineData("Base", CpuFeature.Sse41)]
	[InlineData("SandyBridge", CpuFeature.Sse41 | CpuFeature.Popcnt | CpuFeature.Avx)]
	[InlineData("Haswell", CpuFeature.All)]
	[InlineData("Modern", CpuFeature.All)]
	public void GenerationDefinesFeatures(string generation, CpuFeature expected)
	{
		Assert.Equal(expected, CpuFeatures.ForGeneration(generation));
	}

	[Theory]
	[InlineData("x86")]
	[InlineData("x64")]
	public void TargetSettingsApplyGeneration(string platform)
	{
		var settings = new MosaSettings();
		Assert.Equal(CpuFeature.All, CpuFeatures.ForTarget(settings, platform));

		settings.CpuGeneration = "SandyBridge";
		Assert.Equal(CpuFeature.Sse41 | CpuFeature.Popcnt | CpuFeature.Avx, CpuFeatures.ForTarget(settings, platform));

		settings.CpuGeneration = "Base";
		Assert.Equal(CpuFeature.Sse41, CpuFeatures.ForTarget(settings, platform));
	}

	[Theory]
	[InlineData("ARM32")]
	[InlineData("ARM64")]
	public void ArmGenerationsDoNotApplyX86FeatureRules(string platform)
	{
		var settings = new MosaSettings { CpuGeneration = "v7" };

		Assert.Equal(CpuFeature.All, CpuFeatures.ForTarget(settings, platform));
	}

	[Theory]
	[InlineData("x86")]
	[InlineData("x64")]
	public void InvalidTargetGenerationIsRejected(string platform)
	{
		var settings = new MosaSettings { CpuGeneration = "unknown" };

		Assert.Throws<ArgumentException>(() => CpuFeatures.ForTarget(settings, platform));
	}

	[Fact]
	public void InvalidGenerationListsAcceptedValues()
	{
		var exception = Assert.Throws<ArgumentException>(() => CpuFeatures.ForGeneration("unknown"));

		foreach (var value in new[] { "Core2", "SandyBridge", "Haswell", "Base", "Modern" })
			Assert.Contains(value, exception.Message);
	}

	[Fact]
	public void RegisteredFeaturesCombineWithDeclaredFeaturesWithoutChangingTransformIdentity()
	{
		var transform = new TestTransform();
		var registered = transform.RequireFeatures(CpuFeature.Bmi2);

		Assert.Same(transform, registered);
		Assert.Equal(CpuFeature.Bmi1 | CpuFeature.Bmi2, transform.EffectiveRequiredFeatures);
		Assert.False(CpuFeatures.Contains(CpuFeature.Bmi1, transform.EffectiveRequiredFeatures));
		Assert.True(CpuFeatures.Contains(CpuFeature.All, transform.EffectiveRequiredFeatures));
	}

	private sealed class TestTransform : BaseTransform
	{
		public TestTransform() : base(TransformType.Manual)
		{
		}

		public override CpuFeature RequiredFeatures => CpuFeature.Bmi1;

		public override bool Match(Context context, Transform transform) => true;

		public override void Transform(Context context, Transform transform)
		{
		}
	}
}
