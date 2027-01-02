// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.CompilerStages;
using Mosa.Compiler.x64.CompilerStages;
using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Compiler.x64.xUnit;

public sealed class BootPipelineTests
{
	[Theory]
	[InlineData("bios", "elf64", true)]
	[InlineData("uefi", "elf64", true)]
	[InlineData("bios", "binary", false)]
	public void SelectsBootProtocolForImageFormat(string firmware, string format, bool limine)
	{
		var settings = new MosaSettings { ImageFirmware = firmware, LinkerFormat = format, MultibootVersion = "v2" };
		var pipeline = new Pipeline<BaseCompilerStage>();
		pipeline.Add(new TypeInitializerStage());
		pipeline.Add(new LinkerLayoutStage());

		new Architecture().ExtendCompilerPipeline(pipeline, settings);

		Assert.Equal(limine, pipeline.Any(stage => stage is LimineStage));
		Assert.Equal(!limine, pipeline.Any(stage => stage is MultibootStage));
	}
}
