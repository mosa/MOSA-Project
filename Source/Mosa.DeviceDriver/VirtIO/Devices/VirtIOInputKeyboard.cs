// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Keyboard;

namespace Mosa.DeviceDriver.VirtIO.Devices;

/// <summary>Native Linux-input keyboard translation; no PS/2 scan-code decoding.</summary>
public sealed class VirtIOInputKeyboard : VirtIOInput, IKeyboard
{
	private const int QueueCapacity = 64;
	private readonly Key[] keys = new Key[QueueCapacity];
	private int head;
	private int tail;
	private bool pendingDrop;

	public VirtIOInputKeyboard(BaseHardwareAbstraction hal, IVirtIOInitializationWait wait, IVirtIODeviceRegisterAccess registerAccess)
		: base(hal, wait, registerAccess, VirtIOInputRole.Keyboard)
	{ }

	internal VirtIOInputKeyboard(IVirtIOFrameworkRuntime runtime)
		: base(runtime, VirtIOInputRole.Keyboard)
	{ }

	internal VirtIOInputKeyboard(Func<Device, VirtIOInputProtocol> protocolFactory, Func<Device, IVirtIOFrameworkRuntime> runtimeFactory)
		: base(protocolFactory, runtimeFactory, VirtIOInputRole.Keyboard)
	{ }

	public bool ScrollLock { get; set; }
	public bool CapsLock { get; set; }
	public bool NumLock { get; set; }
	public bool Control => LeftControl || RightControl;
	public bool Alt => LeftAlt || RightAlt;
	public bool Shift => LeftShift || RightShift;
	public bool LeftControl { get; private set; }
	public bool RightControl { get; private set; }
	public bool LeftAlt { get; private set; }
	public bool RightAlt { get; private set; }
	public bool LeftShift { get; private set; }
	public bool RightShift { get; private set; }

	public Key GetKeyPressed(bool blocking = false) => GetKeyPressed(blocking, false);

	public Key GetKeyPressed(bool blocking, bool includeNavigationKeys)
	{
		while (true)
		{
			if (TryDequeueKey(includeNavigationKeys, out var key))
				return key;
			PollEvents();
			if (TryDequeueKey(includeNavigationKeys, out key))
				return key;
			if (!blocking)
				return null;
			HAL.Yield();
		}
	}

	private bool TryDequeueKey(bool includeNavigationKeys, out Key result)
	{
		while (head != tail)
		{
			var key = keys[head];
			keys[head] = null;
			head = (head + 1) % QueueCapacity;
			if (key.KeyType == KeyType.RegularKey || includeNavigationKeys && IsSupportedSpecialKey(key.KeyType))
			{
				result = key;
				return true;
			}
		}
		result = null;
		return false;
	}

	internal delegate bool PollEvent(out VirtIOInputEvent inputEvent);

	private void PollEvents() => PollEvents(TryPoll);

	internal void PollEvents(PollEvent tryPoll)
	{
		var budget = QueueCapacity * 2;
		while (budget-- > 0 && tryPoll(out var inputEvent))
		{
			if (inputEvent.Type == VirtIOInputProtocol.EventSynchronization)
			{
				if (inputEvent.Code == VirtIOInputProtocol.SynchronizationDropped)
					BeginDropRecovery();
				else if (inputEvent.Code == VirtIOInputProtocol.SynchronizationReport)
					pendingDrop = false;
				continue;
			}
			if (pendingDrop)
				continue;
			if (inputEvent.Type != VirtIOInputProtocol.EventKey || inputEvent.Value > 1)
				continue;
			var pressed = inputEvent.Value != 0;
			if (UpdateModifier(inputEvent.Code, pressed))
				continue;
			if (!pressed)
				continue;
			var key = LinuxInputKeyMap.Translate(inputEvent.Code, Shift, CapsLock, NumLock, Control, Alt, Shift);
			if (key == null)
				continue;
			var next = (tail + 1) % QueueCapacity;
			if (next == head)
			{
				BeginDropRecovery();
				continue;
			}
			keys[tail] = key;
			tail = next;
		}
	}

	private void BeginDropRecovery()
	{
		head = tail;
		for (var index = 0; index < keys.Length; index++)
			keys[index] = null;
		pendingDrop = true;
		LeftControl = RightControl = LeftAlt = RightAlt = LeftShift = RightShift = false;
	}

	private static bool IsSupportedSpecialKey(KeyType keyType) =>
		keyType is >= KeyType.Home and <= KeyType.Delete or >= KeyType.F1 and <= KeyType.F12;

	private bool UpdateModifier(ushort code, bool pressed)
	{
		switch (code)
		{
			case 29: LeftControl = pressed; return true;
			case 97: RightControl = pressed; return true;
			case 56: LeftAlt = pressed; return true;
			case 100: RightAlt = pressed; return true;
			case 42: LeftShift = pressed; return true;
			case 54: RightShift = pressed; return true;
			case 58: if (pressed) CapsLock = !CapsLock; return true;
			case 69: if (pressed) NumLock = !NumLock; return true;
			case 70: if (pressed) ScrollLock = !ScrollLock; return true;
			default: return false;
		}
	}
}
