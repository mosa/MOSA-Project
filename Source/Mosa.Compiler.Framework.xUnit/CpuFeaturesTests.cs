// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class CpuFeaturesTests
{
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

	[Fact]
	public void Arm32FeaturesAreIndependentOfExistingX86Features()
	{
		var armFeatures = new[] { CpuFeature.MovwMovt, CpuFeature.SdivUdiv, CpuFeature.Clrex, CpuFeature.Barriers, CpuFeature.Neon };
		var combined = CpuFeature.All;

		foreach (var feature in armFeatures)
		{
			Assert.NotEqual(CpuFeature.None, feature);
			Assert.Equal(CpuFeature.None, combined & feature);
			combined |= feature;
		}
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
