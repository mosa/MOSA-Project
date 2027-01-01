// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics.CodeAnalysis;
using Mosa.Runtime;
using Mosa.Runtime.x64;

namespace Mosa.UnitTests.BareMetal.x64;

public static class UnitTestEngine
{
	private const ushort ComPort = 0x3F8;
	private const int PayloadBufferSize = 256;
	private const int BatchCapacity = 1000;
	private const int BatchRecordSize = PayloadBufferSize + 8;
	private const int StackAllocationSize = 512;
	private const int PayloadHeaderSize = 16;
	private const int MaxParameterWords = (byte.MaxValue - PayloadHeaderSize) / 4;
	private const int MaxParameterSlots = MaxParameterWords / 2;

	private static byte[] batchBuffer;
	private static int payloadOffset;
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
		var stackBase = Native.AllocateStackSpace(StackAllocationSize);
		batchBuffer = new byte[BatchCapacity * BatchRecordSize];
		payloadOffset = 8;
		var acknowledged = false;
		var idlePolls = 0;
		var batchCount = 0;
		var receivedCount = 0;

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

			if (messageID == 0 && payloadLength == 0 && !acknowledged)
			{
				acknowledged = true;
			}
			else if (messageID == 0 && payloadLength == 4 && batchCount == 0 && acknowledged)
			{
				batchCount = (int)Read32(payloadOffset);
				if (batchCount <= 0 || batchCount > BatchCapacity)
					HaltInvalidMessage();
			}
			else if (messageID != 0 && batchCount != 0 && payloadLength >= PayloadHeaderSize)
			{
				var record = receivedCount * BatchRecordSize;
				Write32(record, messageID);
				Write32(record + 4, (uint)payloadLength);
				receivedCount++;

				if (receivedCount == batchCount)
				{
					for (var batchIndex = 0; batchIndex < batchCount; batchIndex++)
					{
						var item = batchIndex * BatchRecordSize;
						var id = Read32(item);
						var length = Read32(item + 4);
						var payload = item + 8;
						var methodAddress = Read32(payload) | ((ulong)Read32(payload + 4) << 32);
						var resultType = Read32(payload + 8);
						var parameterWords = Read32(payload + 12);
						var availableParameterWords = (length - PayloadHeaderSize) / 4;

						if (methodAddress == 0 || (length - PayloadHeaderSize) % 4 != 0 || parameterWords > MaxParameterWords
							|| (parameterWords & 1) != 0 || parameterWords != availableParameterWords || parameterWords / 2 > MaxParameterSlots)
							HaltInvalidMessage();

						for (var index = 0u; index < parameterWords; index += 2)
						{
							var slot = index / 2;
							var low = Read32(payload + PayloadHeaderSize + (int)index * 4);
							var high = Read32(payload + PayloadHeaderSize + ((int)index + 1) * 4);
							Native.Set32(stackBase + slot * 8, low);
							Native.Set32(stackBase + slot * 8 + 4, high);
						}

						TerminationObserver.BeginTest(id);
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

						SendResponse(id, result);
						TerminationObserver.EndTest();
					}

					batchCount = 0;
					receivedCount = 0;
				}

				payloadOffset = receivedCount * BatchRecordSize + 8;
			}
			else
			{
				HaltInvalidMessage();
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
			batchBuffer[payloadOffset + bytesReceived - 5] = value;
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

	private static uint Read32(int offset)
	{
		return (uint)(batchBuffer[offset] | (batchBuffer[offset + 1] << 8)
			| (batchBuffer[offset + 2] << 16) | (batchBuffer[offset + 3] << 24));
	}

	private static void Write32(int offset, uint value)
	{
		batchBuffer[offset] = (byte)value;
		batchBuffer[offset + 1] = (byte)(value >> 8);
		batchBuffer[offset + 2] = (byte)(value >> 16);
		batchBuffer[offset + 3] = (byte)(value >> 24);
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
