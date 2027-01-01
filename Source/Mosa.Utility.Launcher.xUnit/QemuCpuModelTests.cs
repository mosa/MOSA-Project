// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Utility.Launcher.xUnit;

public class QemuCpuModelTests
{
	private static readonly System.Func<string, bool, bool, string> GetCpuModel = typeof(Starter)
		.GetMethod("GetQemuCpuModel", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
		.CreateDelegate<System.Func<string, bool, bool, string>>();

	[Theory]
	[InlineData("Core2", "core2duo")]
	[InlineData("Base", "core2duo")]
	[InlineData("SandyBridge", "SandyBridge")]
	[InlineData("Haswell", "Haswell")]
	[InlineData("Modern", "Haswell")]
	public void TcgDisablesUnsupportedFeatures(string generation, string model)
	{
		Assert.Equal(model + ",-pcid,-tsc-deadline,-hle,-invpcid,-rtm", GetCpuModel(generation, false, true));
		Assert.Equal(model + ",-pcid,-tsc-deadline,-hle,-invpcid,-rtm,-lm", GetCpuModel(generation, false, false));
	}

	[Theory]
	[InlineData("Core2", "core2duo")]
	[InlineData("SandyBridge", "SandyBridge")]
	[InlineData("Haswell", "Haswell")]
	public void AccelerationPreservesModelFeatures(string generation, string model)
	{
		Assert.Equal(model, GetCpuModel(generation, true, true));
		Assert.Equal(model + ",-lm", GetCpuModel(generation, true, false));
	}

	[Fact]
	public void RejectsUnknownGeneration()
	{
		Assert.Throws<System.ArgumentException>(() => GetCpuModel("invalid", false, true));
	}
}
