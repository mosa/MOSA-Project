// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.IO;
using Mosa.DeviceSystem.Disks;
using Mosa.DeviceSystem.Framework;

namespace Mosa.Workspace.FileSystem.Debug.Synthetic;

/// <summary>
/// Emulates a ram disk device
/// </summary>
/// <seealso cref="BaseDeviceDriver" />
/// <seealso cref="IDiskDevice" />
public class RamDiskDevice : BaseDeviceDriver, IDiskDevice
{
	/// <summary>
	/// The total blocks
	/// </summary>
	public ulong TotalBlocks { get; }

	/// <summary>
	/// The memory
	/// </summary>
	protected byte[] mem;

	/// <summary>
	/// Initializes a new instance of the <see cref="RamDiskDevice" /> class.
	/// </summary>
	/// <param name="blocks">The blocks.</param>
	public RamDiskDevice(uint blocks)
	{
		TotalBlocks = blocks;
		mem = new byte[checked((int)((ulong)blocks * 512))];
	}

	public override void Initialize()
	{
		Device.Name = "RamDiskDevice_" + ((TotalBlocks * 512) / (1024 * 1024)) + "Mb";
	}

	public override void Probe() => Device.Status = DeviceStatus.Available;

	public override void Start()
	{
		Device.Status = DeviceStatus.Online;
	}

	public override bool OnInterrupt() => true;

	/// <summary>
	/// Gets a value indicating whether this instance can write.
	/// </summary>
	/// <value><c>true</c> if this instance can write; otherwise, <c>false</c>.</value>
	public bool CanWrite
	{ get { return true; } }

	/// <summary>
	/// Gets the size of the block.
	/// </summary>
	/// <value>The size of the block.</value>
	public uint BlockSize
	{ get { return 512; } }

	/// <summary>
	/// Reads the block.
	/// </summary>
	/// <param name="block">The block.</param>
	/// <param name="count">The count.</param>
	/// <returns></returns>
	public byte[] ReadBlock(ulong block, uint count)
	{
		var data = new byte[checked((int)((ulong)count * BlockSize))];
		if (!ReadBlock(block, count, data))
			throw new EndOfStreamException("The requested blocks are outside the RAM disk.");
		return data;
	}

	/// <summary>
	/// Reads the block.
	/// </summary>
	/// <param name="block">The block.</param>
	/// <param name="count">The count.</param>
	/// <param name="data">The data.</param>
	/// <returns></returns>
	public bool ReadBlock(ulong block, uint count, byte[] data) => TransferBlock(block, count, data, false);


	/// <summary>
	/// Writes the block.
	/// </summary>
	/// <param name="block">The block.</param>
	/// <param name="count">The count.</param>
	/// <param name="data">The data.</param>
	/// <returns></returns>
	public bool WriteBlock(ulong block, uint count, byte[] data) => TransferBlock(block, count, data, true);

	private bool TransferBlock(ulong block, uint count, byte[] data, bool write)
	{
		var byteCount = (ulong)count * BlockSize;
		if (data == null || block > TotalBlocks || count > TotalBlocks - block || byteCount > (ulong)data.Length)
			return false;

		var offset = checked((int)(block * BlockSize));
		var length = checked((int)byteCount);
		if (write)
			Array.Copy(data, 0, mem, offset, length);
		else
			Array.Copy(mem, offset, data, 0, length);

		return true;
	}
}
