// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Disks;
using Mosa.DeviceSystem.Framework;

namespace Mosa.Utility.BootImage;

/// <summary>
/// Block File Stream Driver
/// </summary>
/// <seealso cref="BaseDeviceDriver" />
/// <seealso cref="IDiskDevice" />
public class BlockFileStreamDriver : BaseDeviceDriver, IDiskDevice, IDisposable
{
	public string Filename { get; }

	private readonly object sync = new();

	/// <summary>
	/// The disk file
	/// </summary>
	protected FileStream diskFile;

	/// <summary>
	/// The block offset
	/// </summary>
	public ulong BlockOffset = 0;

	/// <summary>
	/// Initializes a new instance of the <see cref="BlockFileStreamDriver" /> class.
	/// </summary>
	/// <param name="filename">The filename.</param>
	public BlockFileStreamDriver(string filename)
	{
		Filename = filename;
		diskFile = new FileStream(Filename, FileMode.OpenOrCreate);
	}

	public override void Initialize()
	{
		Device.Name = "DiskDevice_" + Path.GetFileName(Filename);
	}

	public override void Probe() => Device.Status = DeviceStatus.Available;

	public override void Start()
	{
		Device.Status = DeviceStatus.Online;
	}

	public override bool OnInterrupt() => true;

	/// <summary>
	/// Releases unmanaged and - optionally - managed resources
	/// </summary>
	public void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}

	protected virtual void Dispose(bool disposing)
	{
		if (disposing)
		{
			lock (sync)
				diskFile.Dispose();
		}
	}

	/// <summary>
	/// Gets a value indicating whether this instance can write.
	/// </summary>
	/// <value><c>true</c> if this instance can write; otherwise, <c>false</c>.</value>
	public bool CanWrite => true;

	/// <summary>
	/// Gets the total blocks.
	/// </summary>
	/// <value>The total blocks.</value>
	public ulong TotalBlocks
	{
		get { lock (sync) return (ulong)(diskFile.Length / 512); }
	}

	/// <summary>
	/// Gets the size of the block.
	/// </summary>
	/// <value>The size of the block.</value>
	public uint BlockSize => 512;

	/// <summary>
	/// Reads the block.
	/// </summary>
	/// <param name="block">The block.</param>
	/// <param name="count">The count.</param>
	/// <returns></returns>
	public byte[] ReadBlock(ulong block, uint count)
	{
		var data = new byte[checked((int)((ulong)count * 512))];
		if (!ReadBlock(block, count, data))
			throw new EndOfStreamException("The disk image does not contain the requested blocks.");
		return data;
	}

	/// <summary>
	/// Reads the block.
	/// </summary>
	/// <param name="block">The block.</param>
	/// <param name="count">The count.</param>
	/// <param name="data">The data.</param>
	/// <returns></returns>
	public bool ReadBlock(ulong block, uint count, byte[] data)
	{
		if (data == null || (ulong)data.Length < (ulong)count * 512)
			return false;

		lock (sync)
		{
			var absoluteBlock = block + BlockOffset;
			var maxBlockCount = (ulong)(long.MaxValue / 512);
			if (absoluteBlock < block || absoluteBlock > maxBlockCount || count > maxBlockCount - absoluteBlock)
				return false;

			var length = checked((int)((ulong)count * 512));
			diskFile.Seek((long)(absoluteBlock * 512), SeekOrigin.Begin);
			return diskFile.ReadAtLeast(data.AsSpan(0, length), length, throwOnEndOfStream: false) == length;
		}
	}

	/// <summary>
	/// Writes the block.
	/// </summary>
	/// <param name="block">The block.</param>
	/// <param name="count">The count.</param>
	/// <param name="data">The data.</param>
	/// <returns></returns>
	public bool WriteBlock(ulong block, uint count, byte[] data)
	{
		if (data == null || (ulong)data.Length < (ulong)count * 512)
			return false;

		lock (sync)
		{
			var absoluteBlock = block + BlockOffset;
			var maxBlockCount = (ulong)(long.MaxValue / 512);
			if (absoluteBlock < block || absoluteBlock > maxBlockCount || count > maxBlockCount - absoluteBlock)
				return false;

			var length = checked((int)((ulong)count * 512));
			diskFile.Seek((long)(absoluteBlock * 512), SeekOrigin.Begin);
			diskFile.Write(data, 0, length);
			return true;
		}
	}
}
