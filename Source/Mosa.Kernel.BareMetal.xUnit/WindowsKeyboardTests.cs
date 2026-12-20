// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Generic;
using Mosa.DeviceDriver.ScanCodeMap;
using Mosa.DeviceSystem.Keyboard;
using Xunit;

namespace Mosa.Kernel.BareMetal.xUnit;

public class WindowsKeyboardTests
{
	private sealed class Device : IKeyboardDevice
	{
		private readonly Queue<byte> codes = new();

		public Device(params byte[] codes)
		{
			foreach (var code in codes)
				this.codes.Enqueue(code);
		}

		public byte GetScanCode(bool blocking = false) => codes.Count == 0 ? (byte)0 : codes.Dequeue();
	}

	[Fact]
	public void NavigationIsOptInAndPreservesLegacyCharacterInput()
	{
		var legacy = new Keyboard(new Device(0x49, 0x1e), new US());
		Assert.Null(legacy.GetKeyPressed());
		Assert.Equal('a', legacy.GetKeyPressed().Character);

		var keyboard = new Keyboard(new Device(0xE0, 0x49, 0xE0, 0x51), new US());
		Assert.Null(keyboard.GetKeyPressed(false, true));
		Assert.Equal(KeyType.PageUp, keyboard.GetKeyPressed(false, true).KeyType);
		Assert.Null(keyboard.GetKeyPressed(false, true));
		Assert.Equal(KeyType.PageDown, keyboard.GetKeyPressed(false, true).KeyType);
	}
}
