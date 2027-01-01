// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.MosaTypeSystem;
using Mosa.Compiler.MosaTypeSystem.CLR;
using Xunit;

namespace Mosa.Utility.UnitTests.xUnit;

public class TinyCoreLibMetadataTests
{
	[Fact]
	public void LoadsTinyCoreLibAndResolvesVectorArrayInterfacesAndHelpers()
	{
		var path = Path.Combine(AppContext.BaseDirectory, "Mosa.TinyCoreLib.dll");
		using var loader = new ClrModuleLoader();
		loader.AddSearchPath(AppContext.BaseDirectory);
		loader.LoadModuleFromFile(path);

		var typeSystem = TypeSystem.Load(loader.CreateMetadata(), new ClrTypeResolver());
		var array = typeSystem.AllTypes.First(type => type.ArrayInfo == MosaArrayInfo.Vector && type.ElementType == typeSystem.BuiltIn.I4);
		var interfaces = array.Interfaces.Select(type => type.FullName).ToArray();
		var methods = array.Methods.Select(method => method.Name).ToArray();

		Assert.Contains("Mosa.TinyCoreLib", typeSystem.CorLib.Name);
		Assert.Contains(interfaces, name => name.StartsWith("System.Collections.Generic.IList`1<", StringComparison.Ordinal));
		Assert.Contains(interfaces, name => name.StartsWith("System.Collections.Generic.ICollection`1<", StringComparison.Ordinal));
		Assert.Contains(interfaces, name => name.StartsWith("System.Collections.Generic.IEnumerable`1<", StringComparison.Ordinal));
		Assert.Contains("GetEnumerator", methods);
		Assert.Contains("get_Item", methods);
		Assert.Contains("set_Item", methods);
	}
}
