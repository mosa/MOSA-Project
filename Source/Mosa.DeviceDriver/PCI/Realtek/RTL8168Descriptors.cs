// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.DeviceDriver.PCI.Realtek;

internal static class RTL8168Descriptors
{
	internal const uint OwnedByDevice = 1u << 31;
	internal const uint EndOfRing = 1u << 30;
	internal const uint FirstSegment = 1u << 29;
	internal const uint LastSegment = 1u << 28;
	private const uint ReceiveErrorMask = (1u << 27) | (1u << 23) | (1u << 22) | (1u << 21) | (1u << 20)
		| (1u << 19) | (1u << 18);
	private const uint ReceiveLengthMask = 0x3FFF;
	private const uint BufferLengthMask = 0x1FFF;
	private const uint EthernetFcsLength = 4;

	internal static uint ReceiveBufferCommand(uint bufferLength, bool lastDescriptor)
	{
		if (bufferLength == 0 || bufferLength > BufferLengthMask)
			throw new System.ArgumentOutOfRangeException(nameof(bufferLength));
		return OwnedByDevice | (lastDescriptor ? EndOfRing : 0) | bufferLength;
	}

	internal static uint TransmitCommand(uint frameLength, bool lastDescriptor)
	{
		if (frameLength == 0 || frameLength > BufferLengthMask)
			throw new System.ArgumentOutOfRangeException(nameof(frameLength));
		return OwnedByDevice | FirstSegment | LastSegment | (lastDescriptor ? EndOfRing : 0) | frameLength;
	}

	internal static bool TryGetReceivedFrameLength(uint status, uint bufferLength, uint destinationLength, out uint frameLength)
	{
		frameLength = 0;
		if ((status & OwnedByDevice) != 0 || (status & (FirstSegment | LastSegment)) != (FirstSegment | LastSegment)
			|| (status & ReceiveErrorMask) != 0 || bufferLength == 0 || destinationLength == 0)
			return false;
		var receivedLength = status & ReceiveLengthMask;
		if (receivedLength <= EthernetFcsLength || receivedLength > bufferLength || receivedLength - EthernetFcsLength > destinationLength)
			return false;
		frameLength = receivedLength - EthernetFcsLength;
		return true;
	}
}
