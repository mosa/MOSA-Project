// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.Intel;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public sealed class SerialControllerTests
{
	[Fact]
	public void SetupUsesCorrectUartRegisters()
	{
		var writes = new List<(ushort Address, byte Value)>();
		Platform.IO.Write = (address, value) => writes.Add((address, value));
		try
		{
			SerialController.Setup(SerialController.COM1);

			Assert.Equal(new (ushort, byte)[]
			{
				(0x3F9, 0x00), (0x3FB, 0x80), (0x3F8, 0x01), (0x3F9, 0x00),
				(0x3FB, 0x03), (0x3FA, 0xC7), (0x3FC, 0x0B), (0x3F9, 0x0F),
			}, writes);
		}
		finally
		{
			Platform.IO.Write = null;
		}
	}

	[Fact]
	public void StatusChecksUseLineStatusAndDataPort()
	{
		var reads = new List<ushort>();
		Platform.IO.Read = address =>
		{
			reads.Add(address);
			return address == 0x2FD ? (byte)0x61 : (byte)0xA5;
		};
		try
		{
			Assert.True(SerialController.IsDataReady(SerialController.COM2));
			Assert.Equal((byte)0xA5, SerialController.Read(SerialController.COM2));
			SerialController.WaitForWriteReady(SerialController.COM2);
			SerialController.WaitForWriteComplete(SerialController.COM2);

			Assert.Equal(new ushort[] { 0x2FD, 0x2FD, 0x2F8, 0x2FD, 0x2FD }, reads);
		}
		finally
		{
			Platform.IO.Read = null;
		}
	}
}
