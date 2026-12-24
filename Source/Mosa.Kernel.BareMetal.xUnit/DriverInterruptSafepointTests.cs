// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class DriverInterruptSafepointTests
{
	[Theory]
	[InlineData("Mosa.DeviceSystem", "Mosa.DeviceSystem.Framework.BaseDeviceDriver")]
	[InlineData("Mosa.DeviceSystem", "Mosa.DeviceSystem.Disks.DiskDeviceDriver")]
	[InlineData("Mosa.DeviceSystem", "Mosa.DeviceSystem.Disks.PartitionDeviceDriver")]
	[InlineData("Mosa.FileSystem", "Mosa.FileSystem.FAT.FatFileSystemDevice")]
	[InlineData("Mosa.DeviceDriver", "Mosa.DeviceDriver.ISA.IDEController")]
	[InlineData("Mosa.DeviceDriver", "Mosa.DeviceDriver.ISA.PCIController")]
	[InlineData("Mosa.DeviceDriver", "Mosa.DeviceDriver.ISA.StandardKeyboard")]
	[InlineData("Mosa.DeviceDriver", "Mosa.DeviceDriver.ISA.StandardMouse")]
	[InlineData("Mosa.DeviceDriver", "Mosa.DeviceDriver.PCI.Intel.IntelEthernetController82540EM")]
	[InlineData("Mosa.DeviceDriver", "Mosa.DeviceDriver.PCI.VirtIO.Devices.VirtIONet")]
	[InlineData("Mosa.DeviceDriver", "Mosa.DeviceDriver.PCI.VMware.VMwareSVGA2")]
	[InlineData("Mosa.DeviceDriver", "Mosa.DeviceDriver.PCI.VMware.VMwareVMXNET3")]
	public void InterruptCallbackExcludesCompilerSafepoints(string assemblyName, string typeName)
	{
		var assembly = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, assemblyName + ".dll"));
		var type = assembly.GetType(typeName, throwOnError: true);
		var method = type.GetMethod("OnInterrupt", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public);
		Assert.NotNull(method);
		Assert.True(method.GetCustomAttributesData().Any(attribute => attribute.AttributeType.FullName == "Mosa.Runtime.NoSafePointAttribute") ||
			type.GetCustomAttributesData().Any(attribute => attribute.AttributeType.FullName == "Mosa.Runtime.NoSafePointAttribute"),
			$"{typeName}.OnInterrupt must exclude compiler-inserted safepoints.");
	}
}
