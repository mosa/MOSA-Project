// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime;
using Mosa.Runtime.ARM32;

namespace Mosa.Kernel.BareMetal.ARM32;

internal static class ARM32VideoCoreFramebuffer
{
	private const uint MailboxOffset = 0xB880;
	private const uint MailboxReadOffset = 0x00;
	private const uint MailboxReadStatusOffset = 0x18;
	private const uint MailboxWriteOffset = 0x20;
	private const uint MailboxWriteStatusOffset = 0x38;
	private const uint MailboxEmpty = 1u << 30;
	private const uint MailboxFull = 1u << 31;
	private const uint PropertyChannel = 8;
	private const uint PollLimit = 1000000;
	private const uint WorkspaceAddress = 0x03FFE000;
	private const uint WorkspaceSize = 0x2000;
	private const uint MessageAddress = WorkspaceAddress + 0x1000;
	private const uint ResponseAddress = WorkspaceAddress;
	private const uint FramebufferListAddress = WorkspaceAddress + 0x100;
	private const uint FramebufferInfoAddress = WorkspaceAddress + 0x200;
	private const uint RequestedWidth = 640;
	private const uint RequestedHeight = 480;
	private const uint MessageSize = 120;
	private const uint DataCacheLineSize = 32;

	private static Pointer response;
	private static Pointer framebufferAddress;
	private static uint framebufferSize;

	internal static Pointer Response => response;
	internal static AddressRange WorkspaceRange => new(new Pointer(WorkspaceAddress), WorkspaceSize);
	internal static AddressRange MemoryRange => framebufferAddress.IsNull || framebufferSize == 0
		? new AddressRange(0, 0)
		: new AddressRange(framebufferAddress, framebufferSize);

	internal static void Initialize()
	{
		if (SystemBoard.BoardType is not (BoardType.RaspberryPi2 or BoardType.RaspberryPi3))
		{
			Debug.WriteLine("M1 W framebuffer request.unavailable arch=arm32");
			return;
		}

		var mailbox = MMIO.MMIOBas + MailboxOffset;
		var message = new Pointer(MessageAddress);
		WriteRequest(message);
		CleanMessage(message);
		Native.DataSyncBarrier();

		if (!WriteMailbox(mailbox, MessageAddress | PropertyChannel)
			|| !ReadMailbox(mailbox, MessageAddress, out _))
		{
			Debug.WriteLine("M1 W framebuffer request.timeout arch=arm32");
			return;
		}

		InvalidateMessage(message);
		Native.DataSyncBarrier();

		if (!IsValidResponse(message, out var address, out var size, out var pitch, out var pixelOrder))
		{
			Debug.WriteLine("M1 W framebuffer response.invalid arch=arm32");
			return;
		}

		framebufferAddress = address;
		framebufferSize = size;
		CreateResponse(address, pitch, pixelOrder);
		Debug.WriteLine("M1 I framebuffer videocore.ready arch=arm32");
	}

	private static void WriteRequest(Pointer message)
	{
		for (var offset = 0u; offset < MessageSize; offset += sizeof(uint))
			message.Store32(offset, 0);

		message.Store32(0, MessageSize);
		message.Store32(8, 0x00048003);
		message.Store32(12, 8);
		message.Store32(20, RequestedWidth);
		message.Store32(24, RequestedHeight);
		message.Store32(28, 0x00048004);
		message.Store32(32, 8);
		message.Store32(40, RequestedWidth);
		message.Store32(44, RequestedHeight);
		message.Store32(48, 0x00048005);
		message.Store32(52, 4);
		message.Store32(60, 32);
		message.Store32(64, 0x00048006);
		message.Store32(68, 4);
		message.Store32(76, 1);
		message.Store32(80, 0x00040001);
		message.Store32(84, 8);
		message.Store32(92, 16);
		message.Store32(100, 0x00040008);
		message.Store32(104, 4);
		message.Store32(116, 0);
	}

	private static void CleanMessage(Pointer message)
	{
		for (var offset = 0u; offset < MessageSize; offset += DataCacheLineSize)
			Native.CleanDataCacheLine(message + offset);
	}

	private static void InvalidateMessage(Pointer message)
	{
		for (var offset = 0u; offset < MessageSize; offset += DataCacheLineSize)
			Native.InvalidateDataCacheLine(message + offset);
	}

	private static bool WriteMailbox(Pointer mailbox, uint value)
	{
		for (var attempt = 0u; attempt < PollLimit; attempt++)
		{
			if ((mailbox.Load32(MailboxWriteStatusOffset) & MailboxFull) != 0)
				continue;

			mailbox.Store32(MailboxWriteOffset, value);
			return true;
		}

		return false;
	}

	private static bool ReadMailbox(Pointer mailbox, uint expectedAddress, out uint responseAddress)
	{
		for (var attempt = 0u; attempt < PollLimit; attempt++)
		{
			if ((mailbox.Load32(MailboxReadStatusOffset) & MailboxEmpty) != 0)
				continue;

			var value = mailbox.Load32(MailboxReadOffset);
			if ((value & 0xF) == PropertyChannel && (value & 0xFFFFFFF0) == expectedAddress)
			{
				responseAddress = value & 0xFFFFFFF0;
				return true;
			}
		}

		responseAddress = 0;
		return false;
	}

	private static bool IsValidResponse(Pointer message, out Pointer address, out uint size, out uint pitch, out uint pixelOrder)
	{
		address = Pointer.Zero;
		size = 0;
		pitch = 0;
		pixelOrder = 0;

		if (message.Load32(4) != 0x80000000
			|| !IsTagResponse(message, 8, 8)
			|| !IsTagResponse(message, 28, 8)
			|| !IsTagResponse(message, 48, 4)
			|| !IsTagResponse(message, 64, 4)
			|| !IsTagResponse(message, 80, 8)
			|| !IsTagResponse(message, 100, 4))
			return false;

		var width = message.Load32(20);
		var height = message.Load32(24);
		var virtualWidth = message.Load32(40);
		var virtualHeight = message.Load32(44);
		var depth = message.Load32(60);
		var busAddress = message.Load32(92);
		var allocatedSize = message.Load32(96);
		pitch = message.Load32(112);
		pixelOrder = message.Load32(76);
		if (width != RequestedWidth || height != RequestedHeight || virtualWidth < width || virtualHeight < height
			|| depth != 32 || pixelOrder > 1 || busAddress == 0 || allocatedSize == 0 || pitch < width * 4
			|| (ulong)pitch * height > allocatedSize)
			return false;

		var physicalAddress = busAddress & 0x3FFFFFFF;
		if ((ulong)physicalAddress + allocatedSize > 0x40000000UL)
			return false;

		address = new Pointer(physicalAddress);
		size = allocatedSize;
		return true;
	}

	private static bool IsTagResponse(Pointer message, uint offset, uint expectedLength)
		=> (message.Load32(offset + 8) & 0x80000000) != 0
			&& (message.Load32(offset + 8) & 0x7FFFFFFF) >= expectedLength;

	private static void CreateResponse(Pointer address, uint pitch, uint pixelOrder)
	{
		var responsePointer = new Pointer(ResponseAddress);
		var framebufferList = new Pointer(FramebufferListAddress);
		var framebuffer = new Pointer(FramebufferInfoAddress);
		for (var offset = 0u; offset < 0x100; offset += sizeof(uint))
			responsePointer.Store32(offset, 0);

		responsePointer.Store64(8u, 1UL);
		responsePointer.Store64(16u, (ulong)FramebufferListAddress);
		framebufferList.Store64((ulong)FramebufferInfoAddress);
		framebuffer.Store64(0, address.ToUInt64());
		framebuffer.Store64(8u, (ulong)RequestedWidth);
		framebuffer.Store64(16u, (ulong)RequestedHeight);
		framebuffer.Store64(24u, (ulong)pitch);
		framebuffer.Store16(32, 32);
		framebuffer.Store8(34, 1);
		framebuffer.Store8(35, 8);
		framebuffer.Store8(36, (byte)(pixelOrder == 1 ? 0 : 16));
		framebuffer.Store8(37, 8);
		framebuffer.Store8(38, 8);
		framebuffer.Store8(39, 8);
		framebuffer.Store8(40, (byte)(pixelOrder == 1 ? 16 : 0));
		response = responsePointer;
	}
}
