// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class MosaSettingsTests
{
	[Fact]
	public void LoopStrengthReductionIsEnabledByDefaultAndCanBeOverridden()
	{
		var settings = new MosaSettings();
		Assert.True(settings.LoopStrengthReduction);
		settings.LoadArguments(new[] { "-loop-strength-reduction-off" });
		Assert.False(settings.LoopStrengthReduction);
		settings.SetDefaultSettings();
		Assert.True(settings.LoopStrengthReduction);
		settings.LoadArguments(new[] { "-loop-strength-reduction-off", "-loop-strength-reduction" });
		Assert.True(settings.LoopStrengthReduction);
	}

	[Fact]
	public void TwoPassCanBeDisabledAndReenabled()
	{
		var settings = new MosaSettings();
		Assert.True(settings.TwoPassOptimization);
		settings.LoadArguments(new[] { "-two-pass-off" });
		Assert.False(settings.TwoPassOptimization);
		settings.LoadArguments(new[] { "-two-pass" });
		Assert.True(settings.TwoPassOptimization);
	}

	[Theory]
	[InlineData("-o0", false)]
	[InlineData("-o1", false)]
	[InlineData("-o2", false)]
	[InlineData("-o3", false)]
	[InlineData("-o4", false)]
	[InlineData("-o5", false)]
	[InlineData("-o6", false)]
	[InlineData("-o7", true)]
	[InlineData("-o8", true)]
	[InlineData("-o9", true)]
	[InlineData("-oNone", false)]
	[InlineData("-oMax", true)]
	[InlineData("-oSize", false)]
	[InlineData("-oFast", false)]
	public void OptimizationPresetsSetLoopStrengthReduction(string preset, bool enabled)
	{
		var settings = new MosaSettings();
		settings.LoopStrengthReduction = !enabled;
		settings.LoadArguments(new[] { preset });
		Assert.Equal(enabled, settings.LoopStrengthReduction);
	}

	[Theory]
	[InlineData("-o6", "-loop-strength-reduction", true)]
	[InlineData("-o7", "-loop-strength-reduction-off", false)]
	[InlineData("-loop-strength-reduction", "-o6", false)]
	[InlineData("-loop-strength-reduction-off", "-o7", true)]
	public void LaterArgumentsOverrideLoopStrengthReduction(string first, string second, bool enabled)
	{
		var settings = new MosaSettings();
		settings.LoadArguments(new[] { first, second });
		Assert.Equal(enabled, settings.LoopStrengthReduction);
	}
}
