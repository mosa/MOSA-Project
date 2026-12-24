// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Threading;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Mouse;

namespace Mosa.DeviceDriver.ISA;

//https://github.com/nifanfa/MOSA-Core/blob/master/Source/Mosa.External.x86/Driver/Input/PS2Mouse.cs
//https://forum.osdev.org/viewtopic.php?t=10247
//https://wiki.osdev.org/Mouse_Input

/// <summary>
/// A standard PS/2 mouse. It implements the <see cref="IMouseDevice"/> interface.
/// </summary>
public class StandardMouse : BaseDeviceDriver, IMouseDevice
{
	private enum WaitType
	{
		Read,
		Write
	}

	private enum PhaseType
	{
		HandleAcknowledgeReply,
		HandleState,
		HandleXCoordinate,
		HandleYCoordinate
	}

	private IOPortReadWrite command, data;

	private const byte SetDefaults = 0xF6, EnableDataReporting = 0xF4, SetSampleRate = 0xF3;

	private const int PacketQueueCapacity = 256;
	private readonly int[] packets = new int[PacketQueueCapacity];
	private int packetHead;
	private int packetTail;
	private int droppedPackets;
	private int overflowPending;
	private int latestPacketFlags;
	private uint screenWidth, screenHeight;
	private PhaseType phase;
	private byte packetFlags;
	private byte packetX;

	/// <summary>Number of complete packets discarded because the queue was full, modulo 2^32.</summary>
	public uint DroppedPacketCount => unchecked((uint)Interlocked.CompareExchange(ref droppedPackets, 0, 0));

	public uint X { get; set; }

	public uint Y { get; set; }

	public MouseState State { get; private set; } = MouseState.None;

	public override void Initialize()
	{
		Device.Name = "StandardMouse";

		data = Device.Resources.GetIOPortReadWrite(0, 0);
		command = Device.Resources.GetIOPortReadWrite(1, 0);

		// Enable the auxiliary mouse device
		WaitReady(WaitType.Write);
		command.Write8(0xA8);

		// Enable the interrupts
		WaitReady(WaitType.Write);
		command.Write8(0x20);
		WaitReady(0);
		var status = (byte)(data.Read8() | 3);
		WaitReady(WaitType.Write);
		command.Write8(0x60);
		WaitReady(WaitType.Write);
		data.Write8(status);

		WriteRegister(SetDefaults);
		WriteRegister(EnableDataReporting);
		WriteRegister(SetSampleRate, 200);
		phase = PhaseType.HandleState;
		packetHead = 0;
		packetTail = 0;
		Interlocked.Exchange(ref droppedPackets, 0);
		Interlocked.Exchange(ref overflowPending, 0);
		Interlocked.Exchange(ref latestPacketFlags, 0);
	}

	public override void Probe() => Device.Status = DeviceStatus.Available;

	public override void Start() => Device.Status = DeviceStatus.Online;

	[Mosa.Runtime.NoSafePoint]
	public override bool OnInterrupt()
	{
		if ((command.Read8() & 0x21) != 0x21)
			return false;

		var b = data.Read8();
		switch (phase)
		{
			case PhaseType.HandleAcknowledgeReply:
				if (b == 0xFA)
					phase = PhaseType.HandleState;
				break;
			case PhaseType.HandleState:
				if ((b & (1 << 3)) != 0)
				{
					packetFlags = b;
					phase = PhaseType.HandleXCoordinate;
				}
				break;
			case PhaseType.HandleXCoordinate:
				packetX = b;
				phase = PhaseType.HandleYCoordinate;
				break;
			case PhaseType.HandleYCoordinate:
				Interlocked.Exchange(ref latestPacketFlags, packetFlags);
				var next = (packetTail + 1) % PacketQueueCapacity;
				if (next == Interlocked.CompareExchange(ref packetHead, 0, 0))
				{
					Interlocked.Increment(ref droppedPackets);
					Interlocked.Exchange(ref overflowPending, 1);
				}
				else
				{
					packets[packetTail] = packetFlags | (packetX << 8) | (b << 16);
					Interlocked.Exchange(ref packetTail, next);
				}
				phase = PhaseType.HandleState;
				break;
		}
		return true;
	}

	public override void OnDeferredInterrupt()
	{
		while (packetHead != Interlocked.CompareExchange(ref packetTail, 0, 0))
		{
			var packet = packets[packetHead];
			Interlocked.Exchange(ref packetHead, (packetHead + 1) % PacketQueueCapacity);
			var flags = packet & 0xFF;
			var x = (packet >> 8) & 0xFF;
			var y = (packet >> 16) & 0xFF;
			var xOffset = (flags & 0x40) != 0 ? 0 : (flags & 0x10) != 0 ? x - 256 : x;
			var yOffset = (flags & 0x80) != 0 ? 0 : (flags & 0x20) != 0 ? y - 256 : y;
			X = (uint)Math.Clamp(X + xOffset, 0, screenWidth);
			Y = (uint)Math.Clamp(Y - yOffset, 0, screenHeight);
		}
		State = (Interlocked.CompareExchange(ref latestPacketFlags, 0, 0) & 0x07) switch
		{
			0x01 => MouseState.Left,
			0x02 => MouseState.Right,
			_ => MouseState.None
		};
		if (Interlocked.Exchange(ref overflowPending, 0) != 0)
			HAL.DebugWriteLine("StandardMouse: packet queue full");
	}

	public void SetScreenResolution(uint width, uint height)
	{
		screenWidth = width;
		screenHeight = height;

		X = width / 2;
		Y = height / 2;
	}

	#region Private

	private void WriteRegister(byte value)
	{
		WaitReady(WaitType.Write);
		command.Write8(0xD4);
		WaitReady(WaitType.Write);
		data.Write8(value);

		ReadRegister();
	}

	private void WriteRegister(byte cmd, byte value)
	{
		WriteRegister(cmd);
		WriteRegister(value);
	}

	private byte ReadRegister()
	{
		WaitReady(WaitType.Read);
		return data.Read8();
	}

	private void WaitReady(WaitType type)
	{
		var timeout = 100000;

		switch (type)
		{
			case WaitType.Read:
				{
					while (timeout > 0 && (command.Read8() & 1) != 1)
						timeout--;
					return;
				}
			case WaitType.Write:
				{
					while (timeout > 0 && (command.Read8() & 2) != 0)
						timeout--;
					return;
				}
			default: throw new ArgumentOutOfRangeException(nameof(type));
		}
	}

	#endregion Private
}
