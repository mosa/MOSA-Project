// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using dnlib.DotNet;
using Mosa.Compiler.MosaTypeSystem;
using Mosa.Compiler.MosaTypeSystem.CLR;
using Mosa.UnitTests;
using Mosa.Utility.UnitTests;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class UnitTestLinkerTests
{
	[Fact]
	public void HostTestMethodsExistInBareMetalAssembly()
	{
		using var module = ModuleDefMD.Load(Path.Combine(AppContext.BaseDirectory, "Mosa.UnitTests.dll"));
		var types = module.GetTypes().ToDictionary(type => type.FullName);
		var methods = typeof(MosaUnitTestAttribute).Assembly.GetTypes()
			.SelectMany(type => type.GetMethods())
			.Where(method => method.IsDefined(typeof(MosaUnitTestAttribute)));

		foreach (var method in methods)
		{
			var typeName = method.DeclaringType.FullName.Replace('+', '/');
			Assert.True(types.TryGetValue(typeName, out var type), $"Bare-metal test type '{typeName}' is missing. Rebuild Mosa.UnitTests and Mosa.Utility.UnitTests together.");
			Assert.Contains(type.Methods, candidate => candidate.Name == method.Name && candidate.MethodSig.Params.Count == method.GetParameters().Length);
		}
	}

	[Fact]
	public void MissingCompiledMethodReportsAssemblyMismatch()
	{
		using var loader = new ClrModuleLoader();
		loader.AddSearchPath(AppContext.BaseDirectory);
		loader.LoadModuleFromFile(Path.Combine(AppContext.BaseDirectory, "Mosa.UnitTests.dll"));
		var typeSystem = TypeSystem.Load(loader.CreateMetadata(), new ClrTypeResolver());
		var test = new UnitTestInfo
		{
			FullMethodName = "Mosa.UnitTests.Primitive.StringSubstringTests.MissingMethod",
			Values = []
		};

		var error = Assert.Throws<MissingMethodException>(() => Mosa.Utility.UnitTests.Linker.GetMethodInfo(typeSystem, null, test));

		Assert.Contains(test.FullMethodName, error.Message);
		Assert.Contains("Mosa.UnitTests", error.Message);
		Assert.Contains("Rebuild", error.Message);
	}
}
