// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.IO;

namespace Mosa.FileSystem.FAT;

/// <summary>
/// A buffered stream over a FAT file. Dispose or flush the stream to persist buffered writes.
/// </summary>
/// <remarks>
/// Extending a file initializes the new bytes to zero before publishing its new length.
/// Concurrent access to the same file or stream requires external coordination; file sharing is not enforced.
/// Device failures are reported but FAT updates are not transactional; an interrupted update can require filesystem repair.
/// </remarks>
public class FatFileStream : Stream
{
	/// <summary>
	///
	/// </summary>
	protected uint startCluster;

	/// <summary>
	///
	/// </summary>
	protected uint currentCluster;

	/// <summary>
	///
	/// </summary>
	protected uint directorySector;

	/// <summary>
	///
	/// </summary>
	protected uint directorySectorIndex;

	/// <summary>
	///
	/// </summary>
	protected uint nthCluster;

	/// <summary>
	///
	/// </summary>
	protected long position;

	/// <summary>
	///
	/// </summary>
	protected long length;

	/// <summary>
	///
	/// </summary>
	protected long lengthOnDisk;

	/// <summary>
	///
	/// </summary>
	protected bool canRead;

	/// <summary>
	///
	/// </summary>
	protected bool canWrite;

	/// <summary>
	///
	/// </summary>
	protected byte[] data;

	/// <summary>
	///
	/// </summary>
	protected bool isDirty;

	/// <summary>
	///
	/// </summary>
	protected uint clusterSize;

	/// <summary>
	///
	/// </summary>
	protected FatFileSystem fs;
	private bool disposed;

	/// <summary>
	/// Initializes a new instance of the <see cref="FatFileStream"/> class.
	/// </summary>
	/// <param name="fs">The fs.</param>
	/// <param name="location">The location.</param>
	public FatFileStream(FatFileSystem fs, FatFileLocation location)
		: this(fs, location.FirstCluster, location.DirectorySector, location.DirectorySectorIndex)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="FatFileStream"/> class.
	/// </summary>
	/// <param name="fs">The fs.</param>
	/// <param name="startCluster">The start cluster.</param>
	/// <param name="directorySector">The directory sector.</param>
	/// <param name="directorySectorIndex">Index of the directory sector.</param>
	public FatFileStream(FatFileSystem fs, uint startCluster, uint directorySector, uint directorySectorIndex)
		: this(fs, startCluster, directorySector, directorySectorIndex, fs.IsReadOnly ? FileAccess.Read : FileAccess.ReadWrite)
	{
	}

	public FatFileStream(FatFileSystem fs, uint startCluster, uint directorySector, uint directorySectorIndex, FileAccess access)
	{
		if (access != FileAccess.Read && access != FileAccess.Write && access != FileAccess.ReadWrite)
			throw new ArgumentOutOfRangeException(nameof(access));
		if (fs.IsReadOnly && access != FileAccess.Read)
			throw new NotSupportedException("The FAT file system is read-only.");
		this.fs = fs;
		clusterSize = fs.ClusterSizeInBytes;
		data = new byte[clusterSize];
		this.startCluster = startCluster;
		this.directorySector = directorySector;
		this.directorySectorIndex = directorySectorIndex;
		canRead = access != FileAccess.Write;
		canWrite = access != FileAccess.Read;
		nthCluster = uint.MaxValue;
		lengthOnDisk = fs.GetFileSize(directorySector, directorySectorIndex);
		length = lengthOnDisk;
	}

	/// <summary>
	/// When overridden in a derived class, gets a value indicating whether the current stream supports reading.
	/// </summary>
	/// <value></value>
	/// <returns>true if the stream supports reading; otherwise, false.
	/// </returns>
	public override bool CanRead => !disposed && canRead;

	/// <summary>
	/// When overridden in a derived class, gets a value indicating whether the current stream supports seeking.
	/// </summary>
	/// <value></value>
	/// <returns>true if the stream supports seeking; otherwise, false.
	/// </returns>
	public override bool CanSeek => !disposed;

	/// <summary>
	/// When overridden in a derived class, gets a value indicating whether the current stream supports writing.
	/// </summary>
	/// <value></value>
	/// <returns>true if the stream supports writing; otherwise, false.
	/// </returns>
	public override bool CanWrite => !disposed && canWrite;

	/// <summary>
	/// Gets a value that determines whether the current stream can time out.
	/// </summary>
	/// <value></value>
	/// <returns>
	/// A value that determines whether the current stream can time out.
	/// </returns>
	public override bool CanTimeout => false;

	/// <summary>
	/// When overridden in a derived class, gets the length in bytes of the stream.
	/// </summary>
	/// <value></value>
	/// <returns>
	/// A long value representing the length of the stream in bytes.
	/// </returns>
	/// <exception cref="T:System.NotSupportedException">
	/// A class derived from Stream does not support seeking.
	/// </exception>
	/// <exception cref="T:System.ObjectDisposedException">
	/// Methods were called after the stream was closed.
	/// </exception>
	public override long Length => length;

	/// <summary>
	/// When overridden in a derived class, gets or sets the position within the current stream.
	/// </summary>
	/// <value></value>
	/// <returns>
	/// The current position within the stream.
	/// </returns>
	/// <exception cref="T:IOException">
	/// An I/O error occurs.
	/// </exception>
	/// <exception cref="T:System.NotSupportedException">
	/// The stream does not support seeking.
	/// </exception>
	/// <exception cref="T:System.ObjectDisposedException">
	/// Methods were called after the stream was closed.
	/// </exception>
	public override long Position
	{
		get => position;
		set => Seek(value, SeekOrigin.Begin);
	}

	/// <summary>
	/// When overridden in a derived class, clears all buffers for this stream and causes any buffered data to be written to the underlying device.
	/// </summary>
	/// <exception cref="T:IOException">
	/// An I/O error occurs.
	/// </exception>
	public override void Flush()
	{
		if (disposed)
			throw new ObjectDisposedException(nameof(FatFileStream));
		if (!isDirty)
			return;
		if (currentCluster == 0 || !fs.WriteCluster(currentCluster, data))
			throw new IOException("Unable to write FAT file cluster.");
		isDirty = false;
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing && !disposed)
		{
			Flush();
			disposed = true;
		}
		base.Dispose(disposing);
	}

	/// <summary>
	/// When overridden in a derived class, reads a sequence of bytes from the current stream and advances the position within the stream by the number of bytes read.
	/// </summary>
	/// <param name="buffer">An array of bytes. When this method returns, the buffer contains the specified byte array with the values between <paramref name="offset"/> and (<paramref name="offset"/> + <paramref name="count"/> - 1) replaced by the bytes read from the current source.</param>
	/// <param name="offset">The zero-based byte offset in <paramref name="buffer"/> at which to begin storing the data read from the current stream.</param>
	/// <param name="count">The maximum number of bytes to be read from the current stream.</param>
	/// <returns>
	/// The total number of bytes read into the buffer. This can be less than the number of bytes requested if that many bytes are not currently available, or zero (0) if the end of the stream has been reached.
	/// </returns>
	/// <exception cref="T:System.ArgumentException">
	/// The sum of <paramref name="offset"/> and <paramref name="count"/> is larger than the buffer length.
	/// </exception>
	/// <exception cref="T:System.ArgumentNullException">
	/// 	<paramref name="buffer"/> is null.
	/// </exception>
	/// <exception cref="T:System.ArgumentOutOfRangeException">
	/// 	<paramref name="offset"/> or <paramref name="count"/> is negative.
	/// </exception>
	/// <exception cref="T:IOException">
	/// An I/O error occurs.
	/// </exception>
	/// <exception cref="T:System.NotSupportedException">
	/// The stream does not support reading.
	/// </exception>
	/// <exception cref="T:System.ObjectDisposedException">
	/// Methods were called after the stream was closed.
	/// </exception>
	public override int Read(byte[] buffer, int offset, int count)
	{
		if (buffer == null)
			throw new ArgumentNullException(nameof(buffer));
		if (offset < 0 || count < 0 || offset > buffer.Length - count)
			throw new ArgumentOutOfRangeException();
		if (disposed)
			throw new ObjectDisposedException(nameof(FatFileStream));
		if (!CanRead)
			throw new NotSupportedException();
		if (position >= length)
			return 0;

		int read = 0;
		while (read < count && position < length)
		{
			LoadCluster((uint)(position / clusterSize));
			var index = (int)(position % clusterSize);
			var amount = (int)Math.Min(Math.Min((long)count - read, length - position), clusterSize - index);
			Array.Copy(data, index, buffer, offset + read, amount);
			position += amount;
			read += amount;
		}

		return read;
	}

	/// <summary>
	/// Reads a byte from the stream and advances the position within the stream by one byte, or returns -1 if at the end of the stream.
	/// </summary>
	/// <returns>
	/// The unsigned byte cast to an Int32, or -1 if at the end of the stream.
	/// </returns>
	/// <exception cref="T:System.NotSupportedException">
	/// The stream does not support reading.
	/// </exception>
	/// <exception cref="T:System.ObjectDisposedException">
	/// Methods were called after the stream was closed.
	/// </exception>
	public override int ReadByte()
	{
		if (disposed)
			throw new ObjectDisposedException(nameof(FatFileStream));
		if (!CanRead)
			throw new NotSupportedException();
		if (position >= length)
			return -1;
		LoadCluster((uint)(position / clusterSize));
		return data[(uint)(position++ % clusterSize)];
	}

	/// <summary>
	/// When overridden in a derived class, sets the position within the current stream.
	/// </summary>
	/// <param name="offset">A byte offset relative to the <paramref name="origin"/> parameter.</param>
	/// <param name="origin">A value of type <see cref="T:SeekOrigin"/> indicating the reference point used to obtain the new position.</param>
	/// <returns>
	/// The new position within the current stream.
	/// </returns>
	/// <exception cref="T:IOException">
	/// An I/O error occurs.
	/// </exception>
	/// <exception cref="T:System.NotSupportedException">
	/// The stream does not support seeking, such as if the stream is constructed from a pipe or console output.
	/// </exception>
	/// <exception cref="T:System.ObjectDisposedException">
	/// Methods were called after the stream was closed.
	/// </exception>
	public override long Seek(long offset, SeekOrigin origin)
	{
		if (disposed)
			throw new ObjectDisposedException(nameof(FatFileStream));

		long basis = origin switch
		{
			SeekOrigin.Begin => 0,
			SeekOrigin.Current => position,
			SeekOrigin.End => length,
			_ => throw new ArgumentException("Invalid seek origin.", nameof(origin))
		};
		if (offset > 0 && basis > long.MaxValue - offset)
			throw new IOException("Seek position is too large.");
		long newposition = basis + offset;

		if (newposition < 0)
			throw new InvalidOperationException("Cannot seek before the beginning of the stream.");

		position = newposition;
		return position;
	}

	/// <summary>
	/// Gets the next cluster.
	/// </summary>
	protected bool NextCluster()
	{
		uint newcluster = currentCluster == 0 ? startCluster : fs.GetNextCluster(currentCluster);
		if (newcluster == 0)
			return false;

		ReadCluster(newcluster);
		return true;
	}

	/// <summary>
	/// Gets the next cluster
	/// </summary>
	/// <returns></returns>
	protected bool NextClusterExpand()
	{
		Flush();

		uint newcluster = 0;

		if (currentCluster == 0)
		{
			if (startCluster == 0)
			{
				uint newCluster = fs.AllocateFirstCluster(directorySector, directorySectorIndex);

				if (newCluster == 0)
					return false;

				startCluster = newCluster;
				currentCluster = newCluster;
				isDirty = true;

				// Clear cluster
				for (int i = 0; i < clusterSize; i++)
					data[i] = 0;

				return true;
			}

			newcluster = startCluster;
		}
		else
		{
			newcluster = fs.GetNextCluster(currentCluster);

			if (newcluster == 0)
			{
				uint newCluster = fs.AddCluster(currentCluster);

				if (newCluster == 0)
					return false;

				currentCluster = newCluster;
				isDirty = true;

				// Clear cluster
				for (int i = 0; i < clusterSize; i++)
					data[i] = 0;

				return true;
			}
		}

		ReadCluster(newcluster);

		return true;
	}

	/// <summary>
	/// Reads the cluster.
	/// </summary>
	/// <param name="cluster">The cluster.</param>
	protected void ReadCluster(uint cluster)
	{
		if (cluster == 0)
			throw new InvalidOperationException("Attempted to read cluster zero.");
		if (currentCluster == cluster)
			return;

		Flush();

		if (!fs.ReadCluster(cluster, data))
		{
			currentCluster = 0;
			nthCluster = uint.MaxValue;
			throw new IOException("Unable to read FAT file cluster.");
		}
		currentCluster = cluster;
	}

	private void LoadCluster(uint index, bool volumeLocked = false)
	{
		if (currentCluster != 0 && nthCluster == index)
			return;
		var advance = currentCluster != 0 && nthCluster != uint.MaxValue && index > nthCluster;
		var start = advance ? currentCluster : startCluster;
		var count = advance ? index - nthCluster : index;
		var cluster = volumeLocked ? fs.FindNthClusterCore(start, count) : fs.FindNthCluster(start, count);
		if (cluster == 0)
			throw new IOException("FAT file cluster chain is shorter than its length.");
		ReadCluster(cluster);
		nthCluster = index;
	}

	/// <summary>
	/// When overridden in a derived class, sets the length of the current stream.
	/// </summary>
	/// <param name="value">The desired length of the current stream in bytes.</param>
	/// <exception cref="T:IOException">
	/// An I/O error occurs.
	/// </exception>
	/// <exception cref="T:System.NotSupportedException">
	/// The stream does not support both writing and seeking, such as if the stream is constructed from a pipe or console output.
	/// </exception>
	/// <exception cref="T:System.ObjectDisposedException">
	/// Methods were called after the stream was closed.
	/// </exception>
	public override void SetLength(long value)
	{
		lock (fs.SyncRoot)
			SetLengthCore(value);
	}

	private void SetLengthCore(long value)
	{
		if (value < 0)
			throw new ArgumentOutOfRangeException(nameof(value));
		if (value > uint.MaxValue)
			throw new ArgumentOutOfRangeException(nameof(value));
		if (disposed)
			throw new ObjectDisposedException(nameof(FatFileStream));
		if (!CanWrite)
			throw new NotSupportedException();

		Flush();
		if (value != 0 && startCluster == 0)
		{
			startCluster = fs.AllocateFirstClusterCore(directorySector, directorySectorIndex);
			if (startCluster == 0)
				throw new InvalidOperationException("Unable to allocate first FAT cluster.");
		}

		var oldLength = length;
		if (value > oldLength)
		{
			fs.EnsureFileClusters(startCluster, directorySector, directorySectorIndex, (uint)value);
			for (var at = oldLength; at < value;)
			{
				LoadCluster((uint)(at / clusterSize), true);
				var index = (int)(at % clusterSize);
				var amount = (int)Math.Min(value - at, clusterSize - index);
				Array.Clear(data, index, amount);
				isDirty = true;
				at += amount;
			}
			Flush();
		}

		var updated = false;
		try
		{
			fs.UpdateLengthCore((uint)value, startCluster, directorySector, directorySectorIndex);
			updated = true;
		}
		finally
		{
			currentCluster = 0;
			nthCluster = uint.MaxValue;
			if (!updated)
			{
				length = fs.GetFileSizeCore(directorySector, directorySectorIndex);
				startCluster = fs.GetFileFirstClusterCore(directorySector, directorySectorIndex);
				lengthOnDisk = length;
				if (position > length)
					position = length;
			}
		}
		if (value == 0)
			startCluster = 0;
		length = value;
		lengthOnDisk = value;
		if (position > value)
			position = value;
	}

	/// <summary>
	/// When overridden in a derived class, writes a sequence of bytes to the current stream and advances the current position within this stream by the number of bytes written.
	/// </summary>
	/// <param name="buffer">An array of bytes. This method copies <paramref name="count"/> bytes from <paramref name="buffer"/> to the current stream.</param>
	/// <param name="offset">The zero-based byte offset in <paramref name="buffer"/> at which to begin copying bytes to the current stream.</param>
	/// <param name="count">The number of bytes to be written to the current stream.</param>
	/// <exception cref="T:System.ArgumentException">
	/// The sum of <paramref name="offset"/> and <paramref name="count"/> is greater than the buffer length.
	/// </exception>
	/// <exception cref="T:System.ArgumentNullException">
	/// 	<paramref name="buffer"/> is null.
	/// </exception>
	/// <exception cref="T:System.ArgumentOutOfRangeException">
	/// 	<paramref name="offset"/> or <paramref name="count"/> is negative.
	/// </exception>
	/// <exception cref="T:IOException">
	/// An I/O error occurs.
	/// </exception>
	/// <exception cref="T:System.NotSupportedException">
	/// The stream does not support writing.
	/// </exception>
	/// <exception cref="T:System.ObjectDisposedException">
	/// Methods were called after the stream was closed.
	/// </exception>
	public override void Write(byte[] buffer, int offset, int count)
	{
		if (buffer == null)
			throw new ArgumentNullException(nameof(buffer));
		if (offset < 0 || count < 0 || offset > buffer.Length - count)
			throw new ArgumentOutOfRangeException();
		if (disposed)
			throw new ObjectDisposedException(nameof(FatFileStream));
		if (!CanWrite)
			throw new NotSupportedException();
		if (count == 0)
			return;
		if (position > (long)uint.MaxValue - count)
			throw new IOException("FAT file is too large.");
		var writePosition = position;
		if (position + count > length)
		{
			SetLength(position + count);
			position = writePosition;
		}
		var written = 0;
		while (written < count)
		{
			LoadCluster((uint)(position / clusterSize));
			var index = (int)(position % clusterSize);
			var amount = (int)Math.Min(count - written, clusterSize - index);
			Array.Copy(buffer, offset + written, data, index, amount);
			isDirty = true;
			position += amount;
			written += amount;
		}
	}

	/// <summary>
	/// Writes a byte to the current position in the stream and advances the position within the stream by one byte.
	/// </summary>
	/// <param name="value">The byte to write to the stream.</param>
	/// <exception cref="T:IOException">
	/// An I/O error occurs.
	/// </exception>
	/// <exception cref="T:System.NotSupportedException">
	/// The stream does not support writing, or the stream is already closed.
	/// </exception>
	/// <exception cref="T:System.ObjectDisposedException">
	/// Methods were called after the stream was closed.
	/// </exception>
	public override void WriteByte(byte value)
	{
		Write(new[] { value }, 0, 1);
	}
}
