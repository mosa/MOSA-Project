// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using Xunit;

namespace Mosa.DeviceDriver.xUnit;

public sealed class ProductionRegistryMetadataTests
{
	[Fact]
	public void ProductionAssemblySeparatesDefaultAndExplicitVirtIORegistration()
	{
		var path = Path.Combine(AppContext.BaseDirectory, "Mosa.DeviceDriver.dll");
		Assert.True(File.Exists(path), $"Production assembly not found: {path}");
		using var stream = File.OpenRead(path);
		using var pe = new PEReader(stream);
		var reader = pe.GetMetadataReader();
		var setup = reader.TypeDefinitions
			.Select(handle => reader.GetTypeDefinition(handle))
			.Single(type => reader.GetString(type.Namespace) == "Mosa.DeviceDriver"
				&& reader.GetString(type.Name) == "Setup");
		var methods = setup.GetMethods()
			.Select(handle => reader.GetMethodDefinition(handle))
			.Where(method => reader.GetString(method.Name) == "GetDeviceDriverRegistryEntries")
			.ToArray();

		Assert.Equal(2, methods.Length);
		var defaultMethod = Assert.Single(methods, method => method.GetParameters().Count == 0);
		var explicitMethod = Assert.Single(methods, method => method.GetParameters().Count == 3);
		Assert.Equal(3, explicitMethod.GetParameters().Select(handle => reader.GetParameter(handle)).Count(parameter => parameter.SequenceNumber > 0));
		Assert.DoesNotContain("VirtIONet", ReadUserStrings(reader, pe, defaultMethod));
		Assert.DoesNotContain("VirtIOGPU", ReadUserStrings(reader, pe, defaultMethod));
		Assert.Contains("VirtIONet", ReadUserStrings(reader, pe, explicitMethod));
		Assert.Contains("VirtIOGPU", ReadUserStrings(reader, pe, explicitMethod));

		var commonBuilder = setup.GetMethods()
			.Select(handle => reader.GetMethodDefinition(handle))
			.Single(method => reader.GetString(method.Name) == "CreateDeviceDriverRegistryEntries");
		Assert.DoesNotContain("VirtIONet", ReadUserStrings(reader, pe, commonBuilder));
		Assert.DoesNotContain("VirtIOGPU", ReadUserStrings(reader, pe, commonBuilder));
	}

	private static string[] ReadUserStrings(MetadataReader reader, PEReader pe, MethodDefinition method)
	{
		var body = pe.GetMethodBody(method.RelativeVirtualAddress);
		var il = body.GetILBytes();
		var strings = new List<string>();
		for (var offset = 0; offset + 4 < il.Length; offset++)
		{
			if (il[offset] != 0x72)
				continue;
			var token = BitConverter.ToInt32(il, offset + 1);
			if ((token & unchecked((int)0xFF000000)) != 0x70000000)
				continue;
			try
			{
				strings.Add(reader.GetUserString(MetadataTokens.UserStringHandle(token & 0x00FFFFFF)));
			}
			catch (BadImageFormatException)
			{
				// A byte pattern inside an operand is not necessarily an ldstr opcode.
			}
		}
		return strings.ToArray();
	}
}
