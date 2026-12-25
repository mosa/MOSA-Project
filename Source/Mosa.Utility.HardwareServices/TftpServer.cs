// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace Mosa.Utility.HardwareServices;

/// <summary>A read-only, octet-mode TFTP server. The served directory must be trusted.</summary>
public static class TftpServer
{
	private const int BlockSize = 512;
	private const int MaxBlockSize = 32768;
	private const int MaxWindowSize = 16;
	private const int ProgressBlockInterval = 1024;
	private const int MaxTransfers = 32;
	private const int Attempts = 5;
	private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

	public static async Task RunAsync(IPAddress address, int port, string root, Action<string> output, CancellationToken token, Action activity = null)
	{
		ArgumentNullException.ThrowIfNull(address);
		ArgumentException.ThrowIfNullOrEmpty(root);
		ArgumentNullException.ThrowIfNull(output);
		if (address.AddressFamily != AddressFamily.InterNetwork || address.Equals(IPAddress.Any))
			throw new ArgumentException("A specific IPv4 address is required.", nameof(address));
		if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
			throw new PlatformNotSupportedException("Secure file handle validation requires Windows or Linux.");

		var rootPath = Path.GetFullPath(root);
		CheckComponents(rootPath);
		if (!Directory.Exists(rootPath))
			throw new DirectoryNotFoundException(rootPath);

		using var listener = new UdpClient(new IPEndPoint(address, port));
		using var slots = new SemaphoreSlim(MaxTransfers);
		using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(token);
		var transfers = new HashSet<Task>();
		output($"[TFTP] Listening on {address}:{port}, serving {rootPath} read-only.");
		try
		{
			while (true)
			{
				var request = await listener.ReceiveAsync(shutdown.Token).ConfigureAwait(false);
				foreach (var task in transfers.Where(task => task.IsCompleted).ToArray())
				{
					transfers.Remove(task);
					await task.ConfigureAwait(false);
				}
				if (!slots.Wait(0))
				{
					await SendErrorAsync(listener, request.RemoteEndPoint, 0, "Server busy", shutdown.Token).ConfigureAwait(false);
					continue;
				}
				transfers.Add(ServeAsync(address, rootPath, request, slots, output, shutdown.Token, activity));
			}
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
		}
		finally
		{
			shutdown.Cancel();
			await Task.WhenAll(transfers).ConfigureAwait(false);
		}
	}

	private static async Task ServeAsync(IPAddress address, string root, UdpReceiveResult request, SemaphoreSlim slots, Action<string> output, CancellationToken token, Action activity)
	{
		try
		{
			using var transfer = new UdpClient(new IPEndPoint(address, 0));
			var client = request.RemoteEndPoint;
			var data = request.Buffer;
			if (data.Length < 4 || data.Length > 512 || data[0] != 0 || data[1] != 1)
			{
				await SendErrorAsync(transfer, client, 4, "Only read requests are supported", token).ConfigureAwait(false);
				return;
			}

			var fields = ParseFields(data);
			if (fields == null || fields.Count < 2 || fields[0].Length == 0 || fields[1].Length == 0)
			{
				await SendErrorAsync(transfer, client, 4, "Malformed request", token).ConfigureAwait(false);
				return;
			}
			if (fields.Count % 2 != 0 || fields.Exists(field => field.Length == 0))
			{
				await SendErrorAsync(transfer, client, 4, "Malformed options", token).ConfigureAwait(false);
				return;
			}
			if (!string.Equals(fields[1], "octet", StringComparison.OrdinalIgnoreCase))
			{
				await SendErrorAsync(transfer, client, 4, "Only octet mode is supported", token).ConfigureAwait(false);
				return;
			}

			var blockSize = BlockSize;
			var windowSize = 1;
			var accepted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			for (var index = 2; index < fields.Count; index += 2)
			{
				var option = fields[index];
				if (!seen.Add(option))
				{
					await SendErrorAsync(transfer, client, 8, "Duplicate TFTP option", token).ConfigureAwait(false);
					return;
				}
				if (!option.Equals("blksize", StringComparison.OrdinalIgnoreCase) && !option.Equals("windowsize", StringComparison.OrdinalIgnoreCase) && !option.Equals("tsize", StringComparison.OrdinalIgnoreCase))
					continue;
				accepted.Add(option);
				var value = fields[index + 1];
				if (value.Any(c => c < '0' || c > '9') ||
					!int.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var requested) ||
					(option.Equals("blksize", StringComparison.OrdinalIgnoreCase) && requested is < 8 or > 65464) ||
					(option.Equals("windowsize", StringComparison.OrdinalIgnoreCase) && requested is < 1 or > 65535) ||
					(option.Equals("tsize", StringComparison.OrdinalIgnoreCase) && requested != 0))
				{
					await SendErrorAsync(transfer, client, 8, "Invalid TFTP option", token).ConfigureAwait(false);
					return;
				}
				if (option.Equals("blksize", StringComparison.OrdinalIgnoreCase)) blockSize = Math.Min(requested, MaxBlockSize);
				if (option.Equals("windowsize", StringComparison.OrdinalIgnoreCase)) windowSize = Math.Min(requested, MaxWindowSize);
			}

			FileStream file;
			try
			{
				file = OpenFile(root, fields[0]);
			}
			catch (FileNotFoundException)
			{
				await SendErrorAsync(transfer, client, 1, "File not found", token).ConfigureAwait(false);
				return;
			}
			catch (DirectoryNotFoundException)
			{
				await SendErrorAsync(transfer, client, 1, "File not found", token).ConfigureAwait(false);
				return;
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
			{
				await SendErrorAsync(transfer, client, 2, "Access denied", token).ConfigureAwait(false);
				return;
			}

			output($"[TFTP] Read '{fields[0]}' from {client}, transfer socket {transfer.Client.LocalEndPoint}, size {file.Length} bytes, {blockSize}-byte blocks, window {windowSize}, {fields.Count / 2 - 1 - accepted.Count} options ignored.");
			await using (file.ConfigureAwait(false))
			{
				activity?.Invoke();
				var elapsed = Stopwatch.StartNew();
				var fileSize = file.Length;
				if (accepted.Count != 0)
				{
					var options = new StringBuilder("\0\u0006");
					if (accepted.Contains("blksize")) options.Append("blksize\0").Append(blockSize.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('\0');
					if (accepted.Contains("windowsize")) options.Append("windowsize\0").Append(windowSize.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('\0');
					if (accepted.Contains("tsize")) options.Append("tsize\0").Append(fileSize.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('\0');
					var optionAck = Encoding.ASCII.GetBytes(options.ToString());
					if (!await SendAndWaitForAckAsync(transfer, client, optionAck, optionAck.Length, 0, fields[0], 0, elapsed, output, token).ConfigureAwait(false))
						return;
				}
				var previousProgressTime = TimeSpan.Zero;
				long previousProgressBytes = 0;
				ushort block = 1;
				long acknowledgedBlocks = 0;
				long acknowledgedBytes = 0;
				long lastProgressBlocks = 0;
				while (true)
				{
					file.Position = acknowledgedBytes;
					var packets = new List<byte[]>(windowSize);
					for (var index = 0; index < windowSize; index++)
					{
						var packet = new byte[blockSize + 4];
						var number = unchecked((ushort)(block + index));
						packet[1] = 3;
						packet[2] = (byte)(number >> 8);
						packet[3] = (byte)number;
						var count = 0;
						while (count < blockSize)
						{
							var n = await file.ReadAsync(packet.AsMemory(4 + count, blockSize - count), token).ConfigureAwait(false);
							if (n == 0) break;
							count += n;
						}
						if (count < blockSize) Array.Resize(ref packet, count + 4);
						packets.Add(packet);
						if (count < blockSize) break;
					}
					var acknowledged = await SendWindowAsync(transfer, client, packets, block, fields[0], acknowledgedBytes, elapsed, output, token).ConfigureAwait(false);
					if (acknowledged == 0) return;
					activity?.Invoke();
					for (var index = 0; index < acknowledged; index++)
						acknowledgedBytes += packets[index].Length - 4;
					acknowledgedBlocks += acknowledged;
					block = unchecked((ushort)(block + acknowledged));
					if (acknowledged == packets.Count && packets[^1].Length < blockSize + 4)
					{
						output($"[TFTP] Read '{fields[0]}' to {client} completed: {acknowledgedBytes} bytes, {acknowledgedBlocks} blocks acknowledged, {elapsed.Elapsed.TotalSeconds:F1} seconds elapsed.");
						return;
					}
					if (lastProgressBlocks == 0 || acknowledgedBlocks / ProgressBlockInterval > lastProgressBlocks / ProgressBlockInterval)
					{
						var now = elapsed.Elapsed;
						var percent = fileSize > 0 ? Math.Floor(10000.0 * Math.Min(acknowledgedBytes, fileSize) / fileSize) / 100 : 100;
						var sampleSeconds = (now - previousProgressTime).TotalSeconds;
						var sampleBytes = acknowledgedBytes - previousProgressBytes;
						var eta = previousProgressBytes > 0 && sampleBytes > 0 && sampleSeconds > 0 && acknowledgedBytes <= fileSize
							? FormattableString.Invariant($"{Math.Ceiling((fileSize - acknowledgedBytes) * sampleSeconds / sampleBytes):F0} seconds")
							: "unavailable";
						output(FormattableString.Invariant($"[TFTP] Read '{fields[0]}' to {client}: {acknowledgedBytes} of {fileSize} bytes, {acknowledgedBlocks} blocks acknowledged, {percent:F2}% of bytes, {now.TotalSeconds:F1} seconds elapsed, ETA {eta}."));
						previousProgressTime = now;
						previousProgressBytes = acknowledgedBytes;
						lastProgressBlocks = acknowledgedBlocks;
					}
				}
			}
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested) { }
		catch (Exception ex) when (ex is IOException or SocketException or UnauthorizedAccessException)
		{
			output($"[TFTP] Transfer to {request.RemoteEndPoint} failed: {ex.Message}");
		}
		finally
		{
			slots.Release();
		}
	}

	private static async Task<int> SendWindowAsync(UdpClient transfer, IPEndPoint client, List<byte[]> packets, ushort firstBlock, string filename, long acknowledgedBytes, Stopwatch elapsed, Action<string> output, CancellationToken token)
	{
		for (var attempt = 0; attempt < Attempts; attempt++)
		{
			foreach (var packet in packets)
				await transfer.SendAsync(packet, client, token).ConfigureAwait(false);
			using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
			deadline.CancelAfter(Timeout);
			try
			{
				while (true)
				{
					var reply = await transfer.ReceiveAsync(deadline.Token).ConfigureAwait(false);
					if (!reply.RemoteEndPoint.Equals(client))
					{
						await SendErrorAsync(transfer, reply.RemoteEndPoint, 5, "Unknown transfer ID", deadline.Token).ConfigureAwait(false);
						continue;
					}
					var ack = reply.Buffer;
					if (ack.Length >= 4 && ack[0] == 0 && ack[1] == 5)
					{
						output($"[TFTP] Client {client} reported error {(ack[2] << 8) | ack[3]} for '{filename}', after {acknowledgedBytes} bytes and {elapsed.Elapsed.TotalSeconds:F1} seconds.");
						return 0;
					}
					if (ack.Length != 4 || ack[0] != 0 || ack[1] != 4) continue;
					var number = (ushort)((ack[2] << 8) | ack[3]);
					var advance = unchecked((ushort)(number - firstBlock + 1));
					if (advance > 0 && advance <= packets.Count) return advance;
					if (advance == 0 && packets.Count > 1) break;
				}
			}
			catch (OperationCanceledException) when (!token.IsCancellationRequested)
			{
				output($"[TFTP] Read '{filename}' to {client}: no ACK for window starting at block {firstBlock}, attempt {attempt + 1}/{Attempts}, {acknowledgedBytes} bytes acknowledged, {elapsed.Elapsed.TotalSeconds:F1} seconds elapsed.");
			}
		}
		output($"[TFTP] Transfer to {client} failed to acknowledge window starting at block {firstBlock}.");
		return 0;
	}

	private static async Task<bool> SendAndWaitForAckAsync(UdpClient transfer, IPEndPoint client, byte[] packet, int length, ushort block, string filename, long acknowledgedBytes, Stopwatch elapsed, Action<string> output, CancellationToken token)
	{
		for (var attempt = 0; attempt < Attempts; attempt++)
		{
			await transfer.SendAsync(packet.AsMemory(0, length), client, token).ConfigureAwait(false);
			using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
			deadline.CancelAfter(Timeout);
			try
			{
				while (true)
				{
					var reply = await transfer.ReceiveAsync(deadline.Token).ConfigureAwait(false);
					if (!reply.RemoteEndPoint.Equals(client))
					{
						await SendErrorAsync(transfer, reply.RemoteEndPoint, 5, "Unknown transfer ID", deadline.Token).ConfigureAwait(false);
						continue;
					}
					var ack = reply.Buffer;
					if (ack.Length >= 4 && ack[0] == 0 && ack[1] == 5)
					{
						output($"[TFTP] Client {client} reported error {(ack[2] << 8) | ack[3]} for '{filename}' on block {block}, after {acknowledgedBytes} bytes and {elapsed.Elapsed.TotalSeconds:F1} seconds.");
						return false;
					}
					if (ack.Length == 4 && ack[0] == 0 && ack[1] == 4 && ack[2] == (byte)(block >> 8) && ack[3] == (byte)block)
						return true;
				}
			}
			catch (OperationCanceledException) when (!token.IsCancellationRequested)
			{
				output($"[TFTP] Read '{filename}' to {client}: no ACK for block {block}, attempt {attempt + 1}/{Attempts}, {acknowledgedBytes} bytes acknowledged, {elapsed.Elapsed.TotalSeconds:F1} seconds elapsed.");
			}
		}
		output($"[TFTP] Transfer to {client} timed out on block {block}.");
		return false;
	}

	private static List<string> ParseFields(byte[] data)
	{
		var fields = new List<string>();
		var start = 2;
		for (var i = 2; i < data.Length; i++)
		{
			if (data[i] == 0)
			{
				fields.Add(Encoding.ASCII.GetString(data, start, i - start));
				start = i + 1;
			}
			else if (data[i] < 32 || data[i] > 126) return null;
		}
		return start == data.Length ? fields : null;
	}

	private static FileStream OpenFile(string root, string name)
	{
		if (name.Contains('\\') || name.Contains(':') || Path.IsPathRooted(name))
			throw new UnauthorizedAccessException();
		var parts = name.Split('/');
		foreach (var part in parts)
			if (part.Length == 0 || part == "." || part == "..") throw new UnauthorizedAccessException();
		var path = Path.GetFullPath(Path.Combine(root, Path.Combine(parts)));
		if (!WithinRoot(root, path)) throw new UnauthorizedAccessException();
		CheckComponents(path);
		var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BlockSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
		try
		{
			// Validate the opened handle, not just the pathname, to close symlink-swap races.
			var actual = GetHandlePath(file.SafeFileHandle);
			if (!WithinRoot(root, actual)) throw new UnauthorizedAccessException();
			return file;
		}
		catch
		{
			file.Dispose();
			throw;
		}
	}

	private static bool WithinRoot(string root, string path)
	{
		var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
		// Case-sensitive comparison also protects Windows directories with case sensitivity enabled.
		return path.StartsWith(prefix, StringComparison.Ordinal);
	}

	private static void CheckComponents(string path)
	{
		var full = Path.GetFullPath(path);
		var current = Path.GetPathRoot(full);
		foreach (var part in full.Substring(current.Length).Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
		{
			current = Path.Combine(current, part);
			if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new UnauthorizedAccessException();
		}
	}

	private static string GetHandlePath(SafeFileHandle handle)
	{
		if (OperatingSystem.IsLinux())
		{
			var link = File.ResolveLinkTarget("/proc/self/fd/" + handle.DangerousGetHandle().ToInt64(), true);
			if (link == null) throw new IOException("Cannot resolve open file handle.");
			return Path.GetFullPath(link.FullName);
		}
		var buffer = new StringBuilder(32768);
		var length = NativeMethods.GetFinalPathNameByHandle(handle, buffer, buffer.Capacity, 0);
		if (length == 0 || length >= buffer.Capacity) throw new IOException("Cannot resolve open file handle.");
		var path = buffer.ToString();
		if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) path = @"\\" + path.Substring(8);
		else if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) path = path.Substring(4);
		return Path.GetFullPath(path);
	}

	private static class NativeMethods
	{
		[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
		internal static extern uint GetFinalPathNameByHandle(SafeFileHandle file, StringBuilder path, int length, uint flags);
	}

	private static async Task SendErrorAsync(UdpClient socket, IPEndPoint endpoint, byte code, string message, CancellationToken token)
	{
		var text = Encoding.ASCII.GetBytes(message);
		var packet = new byte[text.Length + 5];
		packet[1] = 5;
		packet[3] = code;
		Array.Copy(text, 0, packet, 4, text.Length);
		await socket.SendAsync(packet, endpoint, token).ConfigureAwait(false);
	}
}
