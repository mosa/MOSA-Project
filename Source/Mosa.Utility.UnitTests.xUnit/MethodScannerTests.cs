// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework;
using Mosa.Compiler.MosaTypeSystem;
using Mosa.Compiler.MosaTypeSystem.CLR;
using Mosa.Compiler.Platforms;
using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class MethodScannerTests
{
	static MethodScannerTests()
	{
		PlatformRegistrations.Register();
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void VirtualDispatchSchedulesOverrideInEitherDiscoveryOrder(bool allocateFirst)
	{
		using var fixture = new Fixture();
		var baseMethod = fixture.Method("Base", "GetValue");
		var derivedType = fixture.Type("Derived");
		var overrideMethod = fixture.Method("Derived", "GetValue");

		if (allocateFirst)
			fixture.Scanner.TypeAllocated(derivedType, null);

		fixture.Scanner.MethodInvoked(baseMethod, null);

		if (!allocateFirst)
		{
			Assert.DoesNotContain(overrideMethod, fixture.Scheduled);
			fixture.Scanner.TypeAllocated(derivedType, null);
		}

		Assert.Contains(overrideMethod, fixture.Scheduled);
		Assert.DoesNotContain(fixture.Method("Unused", "NeverCalled"), fixture.Scheduled);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void InheritedInterfaceSchedulesImplementationInEitherDiscoveryOrder(bool allocateFirst)
	{
		using var fixture = new Fixture();
		var interfaceMethod = fixture.Method("IValue", "GetValue");
		var derivedType = fixture.Type("Derived");
		var overrideMethod = fixture.Method("Derived", "GetValue");

		if (allocateFirst)
			fixture.Scanner.TypeAllocated(derivedType, null);

		fixture.Scanner.InterfaceMethodInvoked(interfaceMethod, null);

		if (!allocateFirst)
			fixture.Scanner.TypeAllocated(derivedType, null);

		Assert.Contains(overrideMethod, fixture.Scheduled);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void InheritedExplicitInterfaceSchedulesBaseImplementation(bool allocateFirst)
	{
		using var fixture = new Fixture();
		var interfaceMethod = fixture.Method("IValue", "GetValue");
		var derivedType = fixture.Type("ExplicitDerived");
		var implementation = fixture.Type("ExplicitBase").Methods.Single(method => method.Name.EndsWith(".GetValue"));

		Assert.Same(implementation, fixture.Layout.GetInterfaceTable(derivedType, fixture.Type("IValue"))[0]);

		if (allocateFirst)
			fixture.Scanner.TypeAllocated(derivedType, null);

		fixture.Scanner.InterfaceMethodInvoked(interfaceMethod, null);

		if (!allocateFirst)
			fixture.Scanner.TypeAllocated(derivedType, null);

		Assert.Contains(implementation, fixture.Scheduled);
	}

	[Theory]
	[InlineData("ExplicitDerived", "ExplicitBase", true)]
	[InlineData("ExplicitReimplementation", "ExplicitReimplementation", true)]
	[InlineData("ImplicitReimplementation", "ImplicitReimplementation", false)]
	[InlineData("HiddenVirtual", "Base", false)]
	[InlineData("HiddenNonVirtual", "NonVirtualBase", false)]
	[InlineData("Derived", "Derived", false)]
	public void InterfaceTableMapsToCorrectImplementation(string concreteType, string declaringType, bool explicitImplementation)
	{
		using var fixture = new Fixture();
		var implementationType = fixture.Type(declaringType);
		var implementation = explicitImplementation
			? implementationType.Methods.Single(method => method.Name.EndsWith(".GetValue"))
			: fixture.Method(declaringType, "GetValue");

		Assert.Same(implementation, fixture.Layout.GetInterfaceTable(fixture.Type(concreteType), fixture.Type("IValue"))[0]);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ConstructedGenericInterfacePreservesDeclaringType(bool reimplemented)
	{
		using var fixture = new Fixture();
		var derived = fixture.Type("GenericInterfaceDerived");
		var genericBase = derived.BaseType;
		var interfaceType = genericBase.DeclaredInterfaces.Single();
		var concrete = reimplemented ? fixture.Type("GenericInterfaceReimplementation") : derived;
		var expected = reimplemented
			? fixture.Method("GenericInterfaceReimplementation", "GetValue")
			: genericBase.Methods.Single(method => method.Name.EndsWith(".GetValue"));

		Assert.DoesNotContain(interfaceType, derived.DeclaredInterfaces);
		Assert.Equal(reimplemented, concrete.DeclaredInterfaces.Contains(interfaceType));
		Assert.Same(expected, fixture.Layout.GetInterfaceTable(concrete, interfaceType)[0]);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void DefaultInterfaceMethodSchedulesInterfaceBodyInEitherDiscoveryOrder(bool allocateFirst)
	{
		using var fixture = new Fixture();
		var interfaceType = fixture.Type("IDefaultValue");
		var interfaceMethod = fixture.Method("IDefaultValue", "GetValue");
		var concreteType = fixture.Type("DefaultValue");

		Assert.Same(interfaceMethod, Assert.Single(fixture.Layout.GetInterfaceTable(concreteType, interfaceType)));

		if (allocateFirst)
			fixture.Scanner.TypeAllocated(concreteType, null);

		fixture.Scanner.InterfaceMethodInvoked(interfaceMethod, null);

		if (!allocateFirst)
			fixture.Scanner.TypeAllocated(concreteType, null);

		Assert.Contains(interfaceMethod, fixture.Scheduled);
	}

	[Fact]
	public void ClosedGenericInterfaceMethodMapsToClosedImplementation()
	{
		using var fixture = new Fixture();
		var interfaceType = fixture.Type("IGenericMethodValue");
		var concreteType = fixture.Type("GenericMethodValue");
		var interfaceMethod = interfaceType.Methods.Single(method => method.Name == "Echo" && !method.HasOpenGenericParams);
		var table = fixture.Layout.GetInterfaceTable(concreteType, interfaceType);
		var slot = fixture.Layout.GetMethodSlot(interfaceMethod);
		var implementation = table[slot];

		Assert.NotNull(implementation);
		Assert.False(implementation.HasOpenGenericParams);
		Assert.Equal(concreteType, implementation.DeclaringType);
		Assert.Equal(interfaceMethod.Signature.ReturnType, implementation.Signature.ReturnType);
	}

	[Fact]
	public void ReflectiveConstructionRootsPossibleConstructors()
	{
		using var fixture = new Fixture();
		var type = fixture.Type("DynamicallyCreated");
		var constructor = type.Methods.Single(method => method.IsConstructor && method.Signature.Parameters.Count == 0);

		Assert.DoesNotContain(constructor, fixture.Scheduled);
		Assert.False(fixture.Scanner.IsTypeAllocated(type));

		fixture.Scanner.ScheduleReflectiveConstructors(null);
		fixture.Scanner.ScheduleReflectiveConstructors(null);

		Assert.Contains(constructor, fixture.Scheduled);
		Assert.True(fixture.Scanner.IsTypeAllocated(type));
		Assert.DoesNotContain(fixture.Method("Unused", "NeverCalled"), fixture.Scheduled);
	}

	private sealed class Fixture : IDisposable
	{
		private readonly ClrModuleLoader loader = new();
		private readonly MosaCompiler compiler;
		private readonly TypeSystem typeSystem;

		public MethodScanner Scanner { get; }
		public HashSet<MosaMethod> Scheduled { get; }
		public MosaTypeLayout Layout => compiler.TypeLayout;

		public Fixture()
		{
			loader.AddSearchPath(AppContext.BaseDirectory);
			loader.LoadModuleFromFile(Path.Combine(AppContext.BaseDirectory, "Mosa.UnitTests.dll"));
			typeSystem = TypeSystem.Load(loader.CreateMetadata(), new ClrTypeResolver());

			var settings = new MosaSettings();
			settings.SetDefaultSettings();
			settings.Platform = "x86";
			settings.MethodScanner = true;
			compiler = new MosaCompiler(settings, new CompilerHooks(), loader, new ClrTypeResolver());
			compiler.Load(typeSystem);
			compiler.Initialize();

			var internalCompiler = (Mosa.Compiler.Framework.Compiler)typeof(MosaCompiler).GetField("Compiler", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(compiler);
			Scanner = internalCompiler.MethodScanner;
			Scheduled = (HashSet<MosaMethod>)typeof(MethodScanner).GetField("scheduledMethods", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(Scanner);
		}

		public MosaType Type(string name) => typeSystem.GetType($"Mosa.UnitTests.Basic.MethodScannerTests+{name}");

		public MosaMethod Method(string type, string name) => Type(type).FindMethodByName(name);

		public void Dispose()
		{
			compiler.Dispose();
			loader.Dispose();
		}
	}
}
