// Copyright (c) MOSA Project. Licensed under the New BSD License.

using dnlib.DotNet;
using Mosa.Compiler.MosaTypeSystem;
using Mosa.Compiler.MosaTypeSystem.CLR;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class ClrMetadataParameterTests
{
	[Fact]
	public void LoadsParametersWithAndWithoutParameterDefinitions()
	{
		var path = Path.Combine(Path.GetTempPath(), $"MosaParameterTest-{Guid.NewGuid():N}.dll");
		try
		{
			using (var module = ModuleDefMD.Load(Path.Combine(AppContext.BaseDirectory, "Mosa.UnitTests.dll")))
			{
				var type = module.GetTypes().Single(type => type.FullName == "Mosa.UnitTests.Primitive.Int32Tests");
				var method = type.Methods.Single(method => method.Name == "AddI4I4");
				var first = method.ParamDefs.Single(parameter => parameter.Sequence == 1);
				var second = method.ParamDefs.Single(parameter => parameter.Sequence == 2);
				method.ParamDefs.Remove(first);
				second.Attributes = dnlib.DotNet.ParamAttributes.Out;
				module.Write(path);
			}

			using var loader = new ClrModuleLoader();
			loader.AddSearchPath(AppContext.BaseDirectory);
			loader.LoadModuleFromFile(path);
			var typeSystem = TypeSystem.Load(loader.CreateMetadata(), new ClrTypeResolver());
			var methodInfo = typeSystem.GetMethod("Mosa.UnitTests.Primitive.Int32Tests", "AddI4I4");
			var parameters = methodInfo.Signature.Parameters;

			Assert.Equal(2, parameters.Count);
			Assert.Equal((MosaParameterAttributes)0, parameters[0].ParameterAttributes);
			Assert.Empty(parameters[0].CustomAttributes);
			Assert.Same(typeSystem.BuiltIn.I4, parameters[0].ParameterType);
			Assert.Same(methodInfo, parameters[0].DeclaringMethod);
			Assert.Equal("second", parameters[1].Name);
			Assert.Equal(MosaParameterAttributes.Out, parameters[1].ParameterAttributes);
			Assert.Same(typeSystem.BuiltIn.I4, parameters[1].ParameterType);
		}
		finally
		{
			File.Delete(path);
		}
	}
}
