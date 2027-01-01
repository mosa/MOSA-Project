// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.x64;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class AcpiShutdownTablesTests
{
	[Fact]
	public void ParsesExplicitRootS5Package()
	{
		var table = CreateDsdt(new byte[] { 0x08, 0x5C, 0x5F, 0x53, 0x35, 0x5F, 0x12, 6, 2, 0x0A, 5, 0x0A, 6 });
		Assert.True(AcpiShutdownTables.TryGetSleepTypes(table, out var a, out var b));
		Assert.Equal((ushort)(5 << 10), a);
		Assert.Equal((ushort)(6 << 10), b);
	}

	[Theory]
	[InlineData(new byte[] { 0x08, 0x5C, 0x5F, 0x53, 0x35, 0x5F, 0x12, 4, 2, 0, 1 })]
	[InlineData(new byte[] { 0x08, 0x5C, 0x5F, 0x53, 0x35, 0x5F, 0x12, 0x46, 0, 2, 0x0A, 5, 1 })]
	public void ParsesConstantIntegersAndMultiBytePackageLength(byte[] aml)
	{
		Assert.True(AcpiShutdownTables.TryGetSleepTypes(CreateDsdt(aml), out _, out _));
	}

	[Theory]
	[InlineData(new byte[] { })]
	[InlineData(new byte[] { 0x08, 0x5C, 0x5F, 0x53, 0x35, 0x5F, 0x12, 6, 2, 0x0A, 5 })]
	[InlineData(new byte[] { 0x08, 0x5C, 0x5F, 0x53, 0x35, 0x5F, 0x12, 6, 2, 0x0A, 8, 0x0A, 5 })]
	[InlineData(new byte[] { 0x08, 0x5F, 0x53, 0x35, 0x5F, 0x12, 6, 2, 0x0A, 5, 0x0A, 5 })]
	public void RejectsTruncatedInvalidOrNonRootSleepDefinition(byte[] aml)
	{
		Assert.False(AcpiShutdownTables.TryGetSleepTypes(CreateDsdt(aml), out _, out _));
	}

	[Fact]
	public void RejectsAmbiguousDefinitions()
	{
		byte[] aml = [0x08, 0x5C, 0x5F, 0x53, 0x35, 0x5F, 0x12, 4, 2, 0, 1];
		Assert.False(AcpiShutdownTables.TryGetSleepTypes(CreateDsdt(aml.Concat(aml).ToArray()), out _, out _));
	}

	[Theory]
	[InlineData(1, 16, 0, 2, 1028UL, true)]
	[InlineData(0, 16, 0, 2, 1028UL, false)]
	[InlineData(1, 8, 0, 2, 1028UL, false)]
	[InlineData(1, 16, 1, 2, 1028UL, false)]
	[InlineData(1, 16, 0, 3, 1028UL, false)]
	[InlineData(1, 16, 0, 2, 65535UL, false)]
	public void RequiresSupportedIoControlRegister(byte space, byte bits, byte offset, byte access, ulong address, bool expected)
	{
		var fadt = new byte[200];
		fadt[172] = space;
		fadt[173] = bits;
		fadt[174] = offset;
		fadt[175] = access;
		BitConverter.GetBytes(address).CopyTo(fadt, 176);
		Assert.Equal(expected, AcpiShutdownTables.TryGetControlPort(fadt, 64, 172, out _));
	}

	private static byte[] CreateDsdt(byte[] aml)
	{
		var table = new byte[36 + aml.Length];
		aml.CopyTo(table, 36);
		return table;
	}
}
