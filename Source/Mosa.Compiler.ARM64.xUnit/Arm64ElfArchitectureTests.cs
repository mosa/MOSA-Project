// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.Framework.Linker.Elf;
using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Compiler.ARM64.xUnit;

public sealed class Arm64ElfArchitectureTests
{
	[Fact]
	public void Architecture_UsesAArch64MachineAndElf64()
	{
		var architecture = new Architecture();
		var settings = new MosaSettings();
		settings.SetDefaultSettings();

		architecture.UpdateSetting(settings);

		Assert.Equal(MachineType.AArch64, architecture.ElfMachineType);
		Assert.Equal(MachineType.AArch64, architecture.GetElfMachineType(LinkerFormatType.Elf64));
		Assert.Equal("elf64", settings.LinkerFormat);
	}
}
