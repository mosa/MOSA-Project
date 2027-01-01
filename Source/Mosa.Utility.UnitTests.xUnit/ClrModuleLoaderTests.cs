// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.MosaTypeSystem;
using Mosa.Compiler.MosaTypeSystem.CLR;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class ClrModuleLoaderTests
{
	[Fact]
	public void MissingAssemblyReportsRequestedPath()
	{
		using var loader = new ClrModuleLoader();
		var file = Path.Combine("missing-" + Guid.NewGuid(), "input.dll");

		var exception = Assert.Throws<FileNotFoundException>(() => loader.LoadModuleFromFile(file));

		Assert.Equal(file, exception.FileName);
		Assert.Contains(file, exception.Message);
	}

	[Fact]
	public void LoadsAssemblyFromSearchPath()
	{
		using var loader = new ClrModuleLoader();
		loader.AddSearchPath(AppContext.BaseDirectory);

		loader.LoadModuleFromFile("Mosa.UnitTests.dll");
		var typeSystem = TypeSystem.Load(loader.CreateMetadata(), new ClrTypeResolver());

		Assert.Contains(typeSystem.AllTypes, type => type.FullName == "Mosa.UnitTests.ValueType.InitStruct");
	}

	[Fact]
	public void MissingLaterAssemblyReportsItsPath()
	{
		using var loader = new ClrModuleLoader();
		loader.AddSearchPath(AppContext.BaseDirectory);
		var missingFile = "missing-" + Guid.NewGuid() + ".dll";
		IModuleLoader moduleLoader = loader;

		var exception = Assert.Throws<FileNotFoundException>(() => moduleLoader.LoadModuleFromFiles(new[] { "Mosa.UnitTests.dll", missingFile }));

		Assert.Equal(missingFile, exception.FileName);
		Assert.Contains(missingFile, exception.Message);
	}
}
