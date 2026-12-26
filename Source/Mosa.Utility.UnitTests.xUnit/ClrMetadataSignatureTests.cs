// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using dnlib.DotNet;
using Mosa.Compiler.MosaTypeSystem;
using Mosa.Compiler.MosaTypeSystem.CLR;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class ClrMetadataSignatureTests
{
	[Fact]
	public void ResolvesUncachedTypeSignatureByScopedDefinition()
	{
		using var loader = new ClrModuleLoader();
		loader.AddSearchPath(AppContext.BaseDirectory);
		loader.LoadModuleFromFile(Path.Combine(AppContext.BaseDirectory, "Mosa.UnitTests.dll"));
		var metadata = loader.CreateMetadata();
		var typeSystem = TypeSystem.Load(metadata, new ClrTypeResolver());
		var modules = (List<ModuleDefMD>)typeof(ClrModuleLoader).GetProperty("Modules", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(loader);
		var definition = modules.SelectMany(module => module.GetTypes()).Single(type => type.FullName == "Mosa.UnitTests.ValueType.InitStruct");
		var expected = typeSystem.AllTypes.Single(type => type.FullName == definition.FullName);
		var metadataLoader = metadata.GetType().GetProperty("Loader").GetValue(metadata);
		var getType = metadataLoader.GetType().GetMethod("GetType", new[] { typeof(TypeSig) });

		var actual = getType.Invoke(metadataLoader, new object[] { new ClassSig(definition) });

		Assert.Same(expected, actual);
	}
}
