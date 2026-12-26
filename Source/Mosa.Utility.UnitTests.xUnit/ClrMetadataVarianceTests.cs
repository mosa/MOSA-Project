// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.MosaTypeSystem;
using Mosa.Compiler.MosaTypeSystem.CLR;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

/// <summary>
/// Verifies that the variance declared on generic type parameters is read from real
/// assembly metadata.
/// </summary>
public class ClrMetadataVarianceTests
{
	private static TypeSystem LoadUnitTestsTypeSystem()
	{
		var loader = new ClrModuleLoader();
		loader.AddSearchPath(AppContext.BaseDirectory);
		loader.LoadModuleFromFile(Path.Combine(AppContext.BaseDirectory, "Mosa.UnitTests.dll"));

		return TypeSystem.Load(loader.CreateMetadata(), new ClrTypeResolver());
	}

	[Fact]
	public void CovariantInterfaceParameterIsLoaded()
	{
		var typeSystem = LoadUnitTestsTypeSystem();

		var type = typeSystem.GetType("Mosa.UnitTests.Generics.ICovariant`1");

		Assert.NotNull(type);
		Assert.True(type.IsInterface);

		var variance = Assert.Single(type.GenericParameterVariances);
		Assert.Equal(MosaGenericParameterVariance.Covariant, variance);
	}

	[Fact]
	public void ContravariantInterfaceParameterIsLoaded()
	{
		var typeSystem = LoadUnitTestsTypeSystem();

		var type = typeSystem.GetType("Mosa.UnitTests.Generics.IContravariant`1");

		Assert.NotNull(type);
		Assert.True(type.IsInterface);

		var variance = Assert.Single(type.GenericParameterVariances);
		Assert.Equal(MosaGenericParameterVariance.Contravariant, variance);
	}

	[Fact]
	public void InvariantInterfaceParameterIsLoaded()
	{
		var typeSystem = LoadUnitTestsTypeSystem();

		var type = typeSystem.GetType("System.Collections.Generic.IList`1");

		Assert.NotNull(type);
		Assert.True(type.IsInterface);

		var variance = Assert.Single(type.GenericParameterVariances);
		Assert.Equal(MosaGenericParameterVariance.NonVariant, variance);
	}

	[Fact]
	public void MixedVarianceDelegateParametersAreLoaded()
	{
		var typeSystem = LoadUnitTestsTypeSystem();

		var type = typeSystem.GetType("System.Func`2");

		Assert.NotNull(type);
		Assert.True(type.IsDelegate);

		Assert.Equal(2, type.GenericParameterVariances.Count);
		Assert.Equal(MosaGenericParameterVariance.Contravariant, type.GenericParameterVariances[0]);
		Assert.Equal(MosaGenericParameterVariance.Covariant, type.GenericParameterVariances[1]);
	}

	[Fact]
	public void NonGenericTypeHasNoVariances()
	{
		var typeSystem = LoadUnitTestsTypeSystem();

		var type = typeSystem.GetType("Mosa.UnitTests.Generics.CovariantSource");

		Assert.NotNull(type);
		Assert.Empty(type.GenericParameterVariances);
	}

	[Fact]
	public void ConstructedTypeInheritsVariancesFromDefinition()
	{
		var typeSystem = LoadUnitTestsTypeSystem();

		var definition = typeSystem.GetType("Mosa.UnitTests.Generics.ICovariant`1");
		var constructed = typeSystem.GetType("Mosa.UnitTests.Generics.ICovariant`1<Mosa.UnitTests.Generics.CovariantDerived>");

		Assert.NotNull(definition);
		Assert.NotNull(constructed);

		var variance = Assert.Single(constructed.GenericParameterVariances);
		Assert.Equal(MosaGenericParameterVariance.Covariant, variance);
	}
}
