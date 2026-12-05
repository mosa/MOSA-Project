// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class MosaSettingsTests
{
	[Fact]
	public void LoopStrengthReductionIsOptIn()
	{
		var settings = new MosaSettings();
		Assert.False(settings.LoopStrengthReduction);
		settings.LoadArguments(new[] { "-loop-strength-reduction" });
		Assert.True(settings.LoopStrengthReduction);
		settings.SetDefaultSettings();
		Assert.False(settings.LoopStrengthReduction);
		settings.LoadArguments(new[] { "-loop-strength-reduction", "-loop-strength-reduction-off" });
		Assert.False(settings.LoopStrengthReduction);
	}
}
