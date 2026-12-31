// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.DeviceSystem.Disks;
using Mosa.DeviceSystem.Framework;

namespace Mosa.Utility.Composer.Image;

/// <summary>
/// A disk device over a stream, with a fixed block count — the stream
/// counterpart of the filename-based block driver the BootImage
/// generator uses. The stream must be seekable; when it is writable it
/// is sized to the full disk on construction, so unwritten blocks
/// read back as zeros.
/// </summary>
[global::System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "The stream belongs to the caller and is deliberately not disposed.")]
public sealed class StreamDiskDriver : BaseDeviceDriver, IDiskDevice, IDisposable
{
	private readonly Stream stream;
	private readonly object sync = new();

	public StreamDiskDriver(Stream stream, ulong totalBlocks)
	{
		ArgumentNullException.ThrowIfNull(stream);

		if (!stream.CanSeek)
			throw new ArgumentException("The disk stream must be seekable.", nameof(stream));

		this.stream = stream;
		TotalBlocks = totalBlocks;

		if (stream.CanWrite && stream.Length < (long)totalBlocks * (long)BlockSize)
			stream.SetLength((long)totalBlocks * (long)BlockSize);
	}

	public override void Initialize() => Device.Name = "ComposerDisk";

	public override void Probe() => Device.Status = DeviceStatus.Available;

	public override void Start() => Device.Status = DeviceStatus.Online;

	public override bool OnInterrupt() => true;

	public bool CanWrite => stream.CanWrite;

	public ulong TotalBlocks { get; }

	public uint BlockSize => 512;

	public byte[] ReadBlock(ulong block, uint count)
	{
		var data = new byte[checked((int)((ulong)count * BlockSize))];

		if (!ReadBlock(block, count, data))
			throw new EndOfStreamException("The disk stream does not contain the requested blocks.");
		return data;
	}

	public bool ReadBlock(ulong block, uint count, byte[] data)
	{
		if (data == null || (ulong)data.Length < (ulong)count * BlockSize || block + count > TotalBlocks)
			return false;

		lock (sync)
		{
			stream.Seek((long)block * (long)BlockSize, SeekOrigin.Begin);
			stream.ReadExactly(data, 0, checked((int)((ulong)count * BlockSize)));
			return true;
		}
	}

	public bool WriteBlock(ulong block, uint count, byte[] data)
	{
		if (!CanWrite || data == null || (ulong)data.Length < (ulong)count * BlockSize || block + count > TotalBlocks)
			return false;

		lock (sync)
		{
			stream.Seek((long)block * (long)BlockSize, SeekOrigin.Begin);
			stream.Write(data, 0, checked((int)((ulong)count * BlockSize)));
			stream.Flush();
			return true;
		}
	}

	public void Dispose()
	{
		// The stream belongs to the caller; only the driver is dropped.
		GC.SuppressFinalize(this);
	}
}
