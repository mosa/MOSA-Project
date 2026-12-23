// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.PCI.Realtek;

internal interface IRTL8168MdioAccess
{
	uint ReadPhyAccess();

	void WritePhyAccess(uint value);

	bool DelayMicroseconds(uint microseconds);
}

internal sealed class RTL8168Mdio
{
	private const uint Busy = 0x80000000;
	private const uint PollDelayMicroseconds = 25;
	private const uint SettleDelayMicroseconds = 20;
	private const uint PollLimit = 100;
	private readonly IRTL8168MdioAccess access;
	private readonly object sync = new object();
	private bool failed;

	internal RTL8168Mdio(IRTL8168MdioAccess access) => this.access = access;

	internal bool TryRead(byte register, out ushort value)
	{
		value = 0;
		if (register > 31)
			return false;

		lock (sync)
		{
			if (failed)
				return false;
			access.WritePhyAccess((uint)register << 16);
			for (var i = 0u; i < PollLimit; i++)
			{
				var status = access.ReadPhyAccess();
				if (status == uint.MaxValue)
					return Fail();
				if ((status & Busy) != 0)
				{
					if (!access.DelayMicroseconds(SettleDelayMicroseconds))
						return Fail();
					value = (ushort)status;
					return true;
				}

				if (!access.DelayMicroseconds(PollDelayMicroseconds))
					return Fail();
			}
			return Fail();
		}
	}

	internal bool TryWrite(byte register, ushort value)
	{
		if (register > 31)
			return false;

		lock (sync)
		{
			if (failed)
				return false;
			access.WritePhyAccess(Busy | ((uint)register << 16) | value);
			for (var i = 0u; i < PollLimit; i++)
			{
				var status = access.ReadPhyAccess();
				if (status == uint.MaxValue)
					return Fail();
				if ((status & Busy) == 0)
					return access.DelayMicroseconds(SettleDelayMicroseconds) || Fail();

				if (!access.DelayMicroseconds(PollDelayMicroseconds))
					return Fail();
			}
			return Fail();
		}
	}

	private bool Fail()
	{
		failed = true;
		return false;
	}
}
