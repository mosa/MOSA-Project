// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.MosaTypeSystem;
using Mosa.Compiler.MosaTypeSystem.CLR;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

/// <summary>
/// Verifies that generic parameter constraints are read from real assembly metadata.
/// </summary>
public class ClrMetadataConstraintTests
{
	private static TypeSystem LoadUnitTestsTypeSystem()
	{
		var loader = new ClrModuleLoader();
		loader.AddSearchPath(AppContext.BaseDirectory);
		loader.LoadModuleFromFile(Path.Combine(AppContext.BaseDirectory, "Mosa.UnitTests.dll"));

		return TypeSystem.Load(loader.CreateMetadata(), new ClrTypeResolver());
	}

	[Fact]
	public void InterfaceConstraintIsLoaded()
	{
		var typeSystem = LoadUnitTestsTypeSystem();
		var method = typeSystem.GetMethod("Mosa.UnitTests.Generics.StaticAbstractInterfaceTests", "Add");

		Assert.NotNull(method);
		Assert.Equal(2, method.GenericParameterConstraints.Count);

		var constraint = method.GenericParameterConstraints[1];
		var interfaceType = Assert.Single(constraint.Types);

		Assert.True(interfaceType.IsInterface);
		Assert.Equal("Mosa.UnitTests.Generics.IStaticAdd`1<!!0>", interfaceType.FullName);
	}

	[Fact]
	public void UnconstrainedParameterHasNoTypeConstraints()
	{
		var typeSystem = LoadUnitTestsTypeSystem();
		var method = typeSystem.GetMethod("Mosa.UnitTests.Generics.StaticAbstractInterfaceTests", "Add");

		Assert.NotNull(method);
		Assert.Empty(method.GenericParameterConstraints[0].Types);
		Assert.Equal(MosaGenericParameterConstraints.None, method.GenericParameterConstraints[0].Flags);
	}
}
