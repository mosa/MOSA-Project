// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Mouse;

namespace Mosa.DeviceDriver.VirtIO.Devices;

/// <summary>Relative Linux-input pointer with synchronous desktop-context polling.</summary>
public sealed class VirtIOInputMouse : VirtIOInput, IMouseDevice
{
	private uint screenWidth;
	private uint screenHeight;
	private int pendingX;
	private int pendingY;
	private bool left;
	private bool right;
	private bool dropped;

	public VirtIOInputMouse(BaseHardwareAbstraction hal, IVirtIOInitializationWait wait, IVirtIODeviceRegisterAccess registerAccess)
		: base(hal, wait, registerAccess, VirtIOInputRole.RelativePointer)
	{ }

	internal VirtIOInputMouse(IVirtIOFrameworkRuntime runtime)
		: base(runtime, VirtIOInputRole.RelativePointer)
	{ }

	internal VirtIOInputMouse(Func<Device, VirtIOInputProtocol> protocolFactory, Func<Device, IVirtIOFrameworkRuntime> runtimeFactory)
		: base(protocolFactory, runtimeFactory, VirtIOInputRole.RelativePointer)
	{ }

	public uint X { get; set; }
	public uint Y { get; set; }
	public MouseState State { get; private set; }

	public void SetScreenResolution(uint width, uint height)
	{
		lock (Sync)
		{
			screenWidth = width;
			screenHeight = height;
			X = width / 2;
			Y = height / 2;
			pendingX = pendingY = 0;
			State = MouseState.None;
			left = right = false;
		}
	}

	/// <summary>Drain a bounded number of events and publish complete SYN_REPORT updates.</summary>
	public void Poll()
	{
		lock (Sync)
		{
			if (!CanPoll)
				return;
			var budget = 128;
			while (budget-- > 0 && TryPoll(out var inputEvent))
				Process(inputEvent);
		}
	}

	private void Process(VirtIOInputEvent inputEvent)
	{
		if (inputEvent.Type == VirtIOInputProtocol.EventSynchronization)
		{
			if (inputEvent.Code == VirtIOInputProtocol.SynchronizationDropped)
			{
				pendingX = pendingY = 0;
				left = right = false;
				dropped = true;
				State = MouseState.None;
			}
			else if (inputEvent.Code == VirtIOInputProtocol.SynchronizationReport)
			{
				if (!dropped)
				{
					X = Apply(X, pendingX, screenWidth);
					Y = Apply(Y, pendingY, screenHeight);
					State = left ? MouseState.Left : right ? MouseState.Right : MouseState.None;
				}
				pendingX = pendingY = 0;
				dropped = false;
			}
			return;
		}
		if (dropped)
			return;
		if (inputEvent.Type == VirtIOInputProtocol.EventRelative)
		{
			switch (inputEvent.Code)
			{
				case 0: pendingX = ClampAccumulator(pendingX, inputEvent.Value); break;
				case 1: pendingY = ClampAccumulator(pendingY, inputEvent.Value); break;
			}
			return;
		}
		if (inputEvent.Type != VirtIOInputProtocol.EventKey || inputEvent.Value > 1)
			return;
		var pressed = inputEvent.Value != 0;
		switch (inputEvent.Code)
		{
			case 0x110: left = pressed; break;
			case 0x111: right = pressed; break;
		}
	}

	private static int ClampAccumulator(int current, int delta) =>
		(int)Math.Clamp((long)current + delta, -1073741824L, 1073741824L);

	private static uint Apply(uint position, int delta, uint extent)
	{
		var maximum = extent == 0 ? 0L : extent - 1L;
		return (uint)Math.Clamp((long)position + delta, 0, maximum);
	}
}
