// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics.CodeAnalysis;
using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.UnitTests.BareMetal.x64;

public static class UnitTestEngine
{
	private const ushort ComPort = 0x3F8;
	private const int PayloadBufferSize = 256;
	private const int StackAllocationSize = 512;
	private const int PayloadHeaderSize = 16;
	private const int MaxParameterWords = (byte.MaxValue - PayloadHeaderSize) / 4;
	private const int MaxParameterSlots = MaxParameterWords / 2;

	private static ulong stackBase;
	private static ulong payloadBuffer;
	private static uint messageID;
	private static int bytesReceived;
	private static int expectedFrameLength;
	private static int payloadLength;

	[DoesNotReturn]
	public static void Run()
	{
		SetupSerial();
		SendReady();
		PollLoop();
	}

	[DoesNotReturn]
	private static void PollLoop()
	{
		stackBase = Native.AllocateStackSpace(StackAllocationSize);
		payloadBuffer = stackBase + PayloadBufferSize;
		var acknowledged = false;
		var idlePolls = 0;

		while (true)
		{
			if ((Native.In8((ushort)(ComPort + 5)) & 1) == 0)
			{
				if (!acknowledged && ++idlePolls == 1000000)
				{
					SendReady();
					idlePolls = 0;
				}
				Native.Nop();
				continue;
			}

			if (!ReceiveByte(Native.In8(ComPort)))
				continue;

			if (messageID == 0 && payloadLength == 0)
			{
				acknowledged = true;
			}
			else if (payloadLength < PayloadHeaderSize)
			{
				HaltInvalidMessage();
			}
			else
			{
				var methodAddress = Read64(payloadBuffer);
				var resultType = Native.Get32(payloadBuffer + 8);
				var parameterWords = Native.Get32(payloadBuffer + 12);
				var availableParameterWords = (uint)(payloadLength - PayloadHeaderSize) / 4;

				if (methodAddress == 0 || parameterWords > MaxParameterWords || (parameterWords & 1) != 0
					|| parameterWords != availableParameterWords || parameterWords / 2 > MaxParameterSlots)
				{
					HaltInvalidMessage();
				}
				else
				{
					for (var index = 0u; index < parameterWords; index += 2)
					{
						var slot = index / 2;
						var low = Native.Get32(payloadBuffer + PayloadHeaderSize + index * 4);
						var high = Native.Get32(payloadBuffer + PayloadHeaderSize + (index + 1) * 4);
						Native.Set32(stackBase + slot * 8, low);
						Native.Set32(stackBase + slot * 8 + 4, high);
					}

					ulong result;

					switch (resultType)
					{
						case 0:
							Native.FrameCall(methodAddress);
							result = 0;
							break;
						case 1:
						case 2:
							result = Native.FrameCallRetU8(methodAddress);
							break;
						case 3:
							result = Native.FrameCallRetR8(methodAddress);
							break;
						default:
							HaltInvalidMessage();
							continue;
					}

					SendResponse(messageID, result);
				}
			}

			ResetMessage();
		}
	}

	[DoesNotReturn]
	private static void HaltInvalidMessage()
	{
		while (true)
			Native.Hlt();
	}

	private static void SetupSerial()
	{
		Native.Out8((ushort)(ComPort + 1), 0);
		Native.Out8((ushort)(ComPort + 3), 0x80);
		Native.Out8(ComPort, 1);
		Native.Out8((ushort)(ComPort + 1), 0);
		Native.Out8((ushort)(ComPort + 3), 3);
		Native.Out8((ushort)(ComPort + 2), 0xC7);
		Native.Out8((ushort)(ComPort + 4), 3);
	}

	private static bool ReceiveByte(byte value)
	{
		if (bytesReceived < 4)
		{
			messageID |= (uint)value << (bytesReceived * 8);
		}
		else if (bytesReceived == 4)
		{
			payloadLength = value;
			expectedFrameLength = payloadLength + 5;
		}
		else
		{
			Native.Set8(payloadBuffer + (uint)(bytesReceived - 5), value);
		}

		bytesReceived++;
		return expectedFrameLength != 0 && bytesReceived == expectedFrameLength;
	}

	private static void ResetMessage()
	{
		messageID = 0;
		bytesReceived = 0;
		expectedFrameLength = 0;
		payloadLength = 0;
	}

	private static ulong Read64(ulong address)
	{
		return Native.Get32(address) | ((ulong)Native.Get32(address + 4) << 32);
	}

	private static void SendResponse(uint id, ulong result)
	{
		SendInteger(id);
		SendInteger((uint)result);
		SendInteger((uint)(result >> 32));
	}

	private static void SendReady()
	{
		SendInteger(0);
		SendInteger(0x4E554F4D);
		SendInteger(0x34365449);
	}

	private static void SendInteger(uint value)
	{
		SendByte((byte)value);
		SendByte((byte)(value >> 8));
		SendByte((byte)(value >> 16));
		SendByte((byte)(value >> 24));
	}

	private static void SendByte(byte value)
	{
		while ((Native.In8((ushort)(ComPort + 5)) & 0x20) == 0)
			Native.Nop();

		Native.Out8(ComPort, value);
	}
}
