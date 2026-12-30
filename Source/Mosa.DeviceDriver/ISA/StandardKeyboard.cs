// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Keyboard;

namespace Mosa.DeviceDriver.ISA;

/// <summary>
/// A standard PS/2 keyboard. It implements the <see cref="IKeyboardDevice"/> interface, and uses a FIFO (First In First Out) buffer to
/// store the raw scancodes, which can be retrieved using the GetScanCode() method.
/// </summary>
//[ISADeviceDriver(AutoLoad = true, BasePort = 0x60, PortRange = 1, AltBasePort = 0x64, AltPortRange = 1, IRQ = 1, Platforms = PlatformArchitecture.X86AndX64)]
public class StandardKeyboard : BaseDeviceDriver, IKeyboardDevice
{
	private IOPortReadWrite dataPort;
	private IOPortRead statusPort;

	private KeyboardScanCodeQueue scanCodes;
	private int droppedScanCodes;
	private int overflowPending;

	/// <summary>Number of scan codes discarded because the queue was full, modulo 2^32.</summary>
	public uint DroppedScanCodeCount => unchecked((uint)Interlocked.CompareExchange(ref droppedScanCodes, 0, 0));

	public override void Initialize()
	{
		Device.Name = "StandardKeyboard";

		dataPort = Device.Resources.GetIOPortReadWrite(0, 0); // 0x60
		statusPort = Device.Resources.GetIOPortRead(1, 0);    // 0x64

		scanCodes = new KeyboardScanCodeQueue();
		Interlocked.Exchange(ref droppedScanCodes, 0);
		Interlocked.Exchange(ref overflowPending, 0);
	}

	public override void Probe() => Device.Status = DeviceStatus.Available;

	public override void Start() => Device.Status = DeviceStatus.Online;

	[Mosa.Runtime.NoSafePoint]
	public override bool OnInterrupt()
	{
		var state = PS2ControllerLock.Enter();
		try
		{
			return ReadScanCode();
		}
		finally
		{
			PS2ControllerLock.Exit(state);
		}
	}

	public override void OnDeferredInterrupt()
	{
		if (Interlocked.Exchange(ref overflowPending, 0) != 0)
			HAL.DebugWriteLine("StandardKeyboard: scan code queue full");
	}

	public byte GetScanCode(bool blocking = false)
	{
		do
		{
			if (scanCodes.TryDequeue(out var value))
				return value;
			if (!blocking)
				return 0;
			HAL.Yield();
		} while (true);
	}

	[Mosa.Runtime.NoSafePoint]
	private bool ReadScanCode()
	{
		var status = statusPort.Read8();
		if ((status & 0x21) != 0x01)
			return false;

		var data = dataPort.Read8();
		if (!scanCodes.TryEnqueue(data))
		{
			Interlocked.Increment(ref droppedScanCodes);
			Interlocked.Exchange(ref overflowPending, 1);
		}
		return true;
	}
}
