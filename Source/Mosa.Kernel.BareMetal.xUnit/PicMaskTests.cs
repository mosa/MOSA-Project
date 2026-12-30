// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal.Intel;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class PicMaskTests
{
	[Fact]
	public void EnablesAndDisablesMasterAndSlaveIrqsWithoutChangingOtherLines()
	{
		var master = (byte)0xFF;
		var slave = (byte)0xFF;
		Platform.IO.Read = port => port == 0x21 ? master : slave;
		Platform.IO.Write = (port, value) =>
		{
			if (port == 0x21)
				master = value;
			else if (port == 0xA1)
				slave = value;
			else
				throw new InvalidOperationException("Unexpected PIC port");
		};
		Platform.Interrupt.State = 0x200;

		try
		{
			PIC.EnableIRQ(1);
			Assert.Equal(0xFD, master);
			Assert.Equal(0xFF, slave);
			PIC.EnableIRQ(11);
			Assert.Equal(0xF9, master);
			Assert.Equal(0xF7, slave);
			PIC.DisableIRQ(11);
			Assert.Equal(0xF9, master);
			Assert.Equal(0xFF, slave);
			PIC.DisableIRQ(1);
			Assert.Equal(0xFB, master);
			Assert.Equal(0x200u, Platform.Interrupt.State);
			PIC.EnableIRQ(16);
			PIC.DisableIRQ(255);
			Assert.Equal(0xFB, master);
			Assert.Equal(0xFF, slave);
		}
		finally
		{
			Platform.IO.Read = null;
			Platform.IO.Write = null;
			Platform.Interrupt.State = 0;
		}
	}

	[Fact]
	public void MaskAllAndRestoreVerifyBothControllers()
	{
		var master = (byte)0xFA;
		var slave = (byte)0x7F;
		Platform.IO.Read = port => port == 0x21 ? master : slave;
		Platform.IO.Write = (port, value) =>
		{
			if (port == 0x21)
				master = value;
			else if (port == 0xA1)
				slave = value;
			else
				throw new InvalidOperationException("Unexpected PIC port");
		};

		try
		{
			Assert.True(PIC.TryMaskAll(out var savedMaster, out var savedSlave));
			Assert.Equal(0xFF, master);
			Assert.Equal(0xFF, slave);
			Assert.True(PIC.TryRestoreMasks(savedMaster, savedSlave));
			Assert.Equal(0xFA, master);
			Assert.Equal(0x7F, slave);
		}
		finally
		{
			Platform.IO.Read = null;
			Platform.IO.Write = null;
		}
	}

	[Fact]
	public void RestoringTimerMaskPreservesUnrelatedChanges()
	{
		var master = (byte)0xFE;
		Platform.IO.Read = port => port == 0x21 ? master : throw new InvalidOperationException("Unexpected PIC port");
		Platform.IO.Write = (port, value) =>
		{
			if (port != 0x21)
				throw new InvalidOperationException("Unexpected PIC port");
			master = value;
		};
		Platform.Interrupt.State = 0;

		try
		{
			var saved = PIC.MaskIrq0();
			Assert.Equal(0xFF, master);
			PIC.EnableIRQ(1);
			PIC.RestoreIrq0Mask(saved);
			Assert.Equal(0xFC, master);
			Assert.Equal(0u, Platform.Interrupt.State);
		}
		finally
		{
			Platform.IO.Read = null;
			Platform.IO.Write = null;
		}
	}

	[Fact]
	public void ConcurrentMaskUpdatesDoNotLoseChanges()
	{
		for (var round = 0; round < 100; round++)
		{
			var master = (byte)0xFF;
			Parallel.For(0, 8, irq =>
			{
				Platform.IO.Read = port => port == 0x21 ? master : throw new InvalidOperationException("Unexpected PIC port");
				Platform.IO.Write = (port, value) =>
				{
					if (port != 0x21)
						throw new InvalidOperationException("Unexpected PIC port");
					master = value;
				};

				try
				{
					PIC.EnableIRQ((byte)irq);
				}
				finally
				{
					Platform.IO.Read = null;
					Platform.IO.Write = null;
				}
			});
			Assert.Equal(0, master);
		}
	}
}
