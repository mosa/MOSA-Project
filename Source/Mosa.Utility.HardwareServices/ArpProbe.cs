// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.ComponentModel;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Mosa.Utility.HardwareServices;

public static class ArpProbe
{
	public static async Task<PhysicalAddress> ResolveAsync(IPAddress destination, IPAddress source, CancellationToken token)
	{
		ArgumentNullException.ThrowIfNull(destination);
		ArgumentNullException.ThrowIfNull(source);
		if (destination.AddressFamily != AddressFamily.InterNetwork || destination.Equals(IPAddress.Any) ||
			destination.Equals(IPAddress.Broadcast) || IPAddress.IsLoopback(destination) || destination.GetAddressBytes()[0] >= 224)
			throw new ArgumentException("A unicast target IPv4 address is required.", nameof(destination));

		if (source.AddressFamily != AddressFamily.InterNetwork || source.GetAddressBytes()[0] >= 224)
			throw new ArgumentException("A unicast IPv4 source address or 0.0.0.0 is required.", nameof(source));

		if (!OperatingSystem.IsWindows())
			throw new PlatformNotSupportedException("ARP probing currently requires Windows.");

		return await Task.Run(() =>
		{
			var bytes = new byte[8];
			uint length = 6;
			var error = NativeMethods.SendARP(BitConverter.ToUInt32(destination.GetAddressBytes()),
				BitConverter.ToUInt32(source.GetAddressBytes()), bytes, ref length);
			token.ThrowIfCancellationRequested();
			return InterpretResponse(error, bytes, length);
		}, token).ConfigureAwait(false);
	}

	internal static PhysicalAddress InterpretResponse(uint error, byte[] bytes, uint length)
	{
		if (error is 67 or 1168)
			return null;

		if (error != 0)
			throw new Win32Exception((int)error, "ARP resolution failed.");

		if (length != 6 || bytes.Length < 6 || (bytes[0] & 1) != 0 || bytes.Take(6).All(value => value == 0))
			throw new InvalidOperationException("ARP returned an invalid Ethernet address.");

		return new PhysicalAddress(bytes.AsSpan(0, 6).ToArray());
	}

	public static IPAddress[] FindCachedAddresses(IReadOnlyCollection<PhysicalAddress> targets)
	{
		ArgumentNullException.ThrowIfNull(targets);
		if (!OperatingSystem.IsWindows())
			throw new PlatformNotSupportedException("ARP probing currently requires Windows.");

		uint size = 0;
		var error = NativeMethods.GetIpNetTable(IntPtr.Zero, ref size, false);
		if (error == 232)
			return [];

		if (error != 122 || size < 4 || size > 4 + 65536 * 24)
			throw new Win32Exception((int)error, "ARP cache size query failed.");

		var pointer = Marshal.AllocHGlobal((int)size);
		try
		{
			error = NativeMethods.GetIpNetTable(pointer, ref size, false);
			if (error != 0)
				throw new Win32Exception((int)error, "ARP cache query failed.");

			var bytes = new byte[size];
			Marshal.Copy(pointer, bytes, 0, bytes.Length);
			return ReadCachedAddresses(bytes, targets);
		}
		finally
		{
			Marshal.FreeHGlobal(pointer);
		}
	}

	internal static IPAddress[] ReadCachedAddresses(byte[] bytes, IReadOnlyCollection<PhysicalAddress> targets)
	{
		if (bytes.Length < 4 || BitConverter.ToUInt32(bytes) > (bytes.Length - 4) / 24)
			throw new InvalidOperationException("Invalid ARP cache table.");

		var count = BitConverter.ToUInt32(bytes);
		var addresses = new HashSet<IPAddress>();
		for (var index = 0u; index < count; index++)
		{
			var offset = 4 + (int)index * 24;
			if (BitConverter.ToUInt32(bytes, offset + 4) != 6 || BitConverter.ToUInt32(bytes, offset + 20) is not (3 or 4))
				continue;

			var mac = new PhysicalAddress(bytes.AsSpan(offset + 8, 6).ToArray());
			if (targets.Contains(mac))
				addresses.Add(new IPAddress(bytes.AsSpan(offset + 16, 4)));
		}

		return addresses.ToArray();
	}

	private static class NativeMethods
	{
		[DllImport("iphlpapi.dll", ExactSpelling = true)]
		internal static extern uint GetIpNetTable(IntPtr table, ref uint size, [MarshalAs(UnmanagedType.Bool)] bool order);

		[DllImport("iphlpapi.dll", ExactSpelling = true)]
		internal static extern uint SendARP(uint destination, uint source,
			[Out, MarshalAs(UnmanagedType.LPArray, SizeConst = 8)] byte[] mac, ref uint length);
	}
}
