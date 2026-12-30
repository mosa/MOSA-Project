// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.Runtime;

namespace Mosa.Kernel.BareMetal.Intel;

public interface IIoApicRegisters
{
	[NoSafePoint]
	uint Read(byte register);

	[NoSafePoint]
	void Write(byte register, uint value);
}

[NoSafePoint]
public sealed class IoApicMmioRegisters(Pointer address) : IIoApicRegisters
{
	public uint Read(byte register)
	{
		address.Store32(0, register);
		return address.Load32(0x10);
	}

	public void Write(byte register, uint value)
	{
		address.Store32(0, register);
		address.Store32(0x10, value);
	}
}

[NoSafePoint]
public sealed class IoApicController
{
	private const uint Masked = 1u << 16;
	private const uint LevelTriggered = 1u << 15;
	private const uint RemoteIrr = 1u << 14;
	private const uint ActiveLow = 1u << 13;
	private const uint DeliveryPending = 1u << 12;
	private const uint WritableLowBits = Masked | LevelTriggered | ActiveLow | (1u << 11) | (7u << 8) | 0xFF;
	private readonly IIoApicRegisters registers;
	private readonly bool[] configured;
	private int registerLock;

	public uint GlobalSystemInterruptBase { get; }

	public uint RedirectionCount { get; }

	public IoApicController(IIoApicRegisters registers, uint globalSystemInterruptBase)
	{
		this.registers = registers ?? throw new System.ArgumentNullException(nameof(registers));
		GlobalSystemInterruptBase = globalSystemInterruptBase;
		RedirectionCount = ((registers.Read(1) >> 16) & 0xFF) + 1;
		if (RedirectionCount > 120 || globalSystemInterruptBase > uint.MaxValue - (RedirectionCount - 1))
			throw new System.InvalidOperationException("Invalid IOAPIC redirection range");

		configured = new bool[RedirectionCount];
	}

	public bool Contains(uint gsi) => gsi >= GlobalSystemInterruptBase && gsi - GlobalSystemInterruptBase < RedirectionCount;

	public bool TryMaskAll()
	{
		var state = Lock();
		try
		{
			for (var index = 0u; index < RedirectionCount; index++)
				configured[index] = false;

			var success = true;
			for (var index = 0u; index < RedirectionCount; index++)
			{
				var register = LowRegister(index);
				registers.Write(register, registers.Read(register) | Masked);
				if ((registers.Read(register) & Masked) == 0)
					success = false;
			}

			return success;
		}
		finally
		{
			Unlock(state);
		}
	}

	public bool TryConfigureMasked(uint gsi, byte vector, byte destinationApicId, bool activeLow, bool levelTriggered)
	{
		if (!Contains(gsi) || vector < 32 || vector >= 245 || destinationApicId == byte.MaxValue)
			return false;

		var state = Lock();
		try
		{
			var lowRegister = LowRegister(gsi - GlobalSystemInterruptBase);
			var oldLow = registers.Read(lowRegister);
			if ((oldLow & Masked) == 0 || (oldLow & (RemoteIrr | DeliveryPending)) != 0)
				return false;

			var highRegister = (byte)(lowRegister + 1);
			var low = Masked | vector | (activeLow ? ActiveLow : 0) | (levelTriggered ? LevelTriggered : 0);
			var high = (uint)destinationApicId << 24;
			registers.Write(highRegister, high);
			registers.Write(lowRegister, low);
			var verified = (registers.Read(lowRegister) & WritableLowBits) == low &&
				(registers.Read(highRegister) & 0xFF000000) == high;
			configured[gsi - GlobalSystemInterruptBase] = verified;
			return verified;
		}
		finally
		{
			Unlock(state);
		}
	}

	public bool TrySetElectricalMasked(uint gsi, bool activeLow, bool levelTriggered)
	{
		if (!Contains(gsi))
			return false;

		var state = Lock();
		try
		{
			var index = gsi - GlobalSystemInterruptBase;
			var register = LowRegister(index);
			var low = registers.Read(register);
			if (!configured[index] || (low & Masked) == 0 || (low & (RemoteIrr | DeliveryPending)) != 0)
				return false;

			var updated = (low & ~(ActiveLow | LevelTriggered)) | (activeLow ? ActiveLow : 0) | (levelTriggered ? LevelTriggered : 0);
			registers.Write(register, updated);
			var verified = (registers.Read(register) & WritableLowBits) == (updated & WritableLowBits);
			configured[index] = verified;
			return verified;
		}
		finally
		{
			Unlock(state);
		}
	}

	public bool TryRetargetMasked(uint gsi, byte destinationApicId)
	{
		if (!Contains(gsi) || destinationApicId == byte.MaxValue)
			return false;

		var state = Lock();
		try
		{
			var index = gsi - GlobalSystemInterruptBase;
			var lowRegister = LowRegister(index);
			var low = registers.Read(lowRegister);
			if (!configured[index] || (low & Masked) == 0 || (low & (RemoteIrr | DeliveryPending)) != 0)
				return false;

			var highRegister = (byte)(lowRegister + 1);
			var high = (uint)destinationApicId << 24;
			registers.Write(highRegister, high);
			var verified = (registers.Read(highRegister) & 0xFF000000) == high &&
				(registers.Read(lowRegister) & WritableLowBits) == (low & WritableLowBits);
			configured[index] = verified;
			return verified;
		}
		finally
		{
			Unlock(state);
		}
	}

	public bool TrySetMasked(uint gsi, bool masked)
	{
		if (!Contains(gsi))
			return false;

		var state = Lock();
		try
		{
			var index = gsi - GlobalSystemInterruptBase;
			if (!masked && !configured[index])
				return false;

			var register = LowRegister(index);
			var low = registers.Read(register);
			var updated = masked ? low | Masked : low & ~Masked;
			registers.Write(register, updated);
			return (registers.Read(register) & Masked) == (updated & Masked);
		}
		finally
		{
			Unlock(state);
		}
	}

	private static byte LowRegister(uint index) => (byte)(0x10 + index * 2);

	private uint Lock()
	{
		var state = Platform.Interrupt.SaveAndDisable();
		while (Interlocked.CompareExchange(ref registerLock, 1, 0) != 0)
			Platform.Interrupt.ServicePendingShootdown();
		return state;
	}

	private void Unlock(uint state)
	{
		Interlocked.Exchange(ref registerLock, 0);
		Platform.Interrupt.Restore(state);
	}
}
