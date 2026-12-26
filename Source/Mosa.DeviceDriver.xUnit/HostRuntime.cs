// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Mosa.Runtime;

/// <summary>
/// Host-test implementation of the numeric Pointer surface used by linked device sources.
/// This file is not included in production projects.
/// </summary>
public readonly struct Pointer
{
	private readonly ulong value;

	public static Pointer Zero => new Pointer(0);

	public static int Size => sizeof(ulong);

	public bool IsNull => value == 0;

	public Pointer(int value) => this.value = (uint)value;

	public Pointer(uint value) => this.value = value;

	public Pointer(long value) => this.value = (ulong)value;

	public Pointer(ulong value) => this.value = value;

	public int ToInt32() => (int)value;

	public long ToInt64() => (long)value;

	public uint ToUInt32() => (uint)value;

	public ulong ToUInt64() => value;

	public byte Load8(uint offset) => HostMemory.Read8(value + offset);
	public byte Load8(int offset) => HostMemory.Read8(value + (ulong)offset);

	public ushort Load16(uint offset) => HostMemory.Read16(value + offset);
	public ushort Load16(int offset) => HostMemory.Read16(value + (ulong)offset);

	public uint Load32(uint offset) => HostMemory.Read32(value + offset);
	public uint Load32(int offset) => HostMemory.Read32(value + (ulong)offset);

	public ulong Load64(uint offset) => HostMemory.Read64(value + offset);
	public ulong Load64(int offset) => HostMemory.Read64(value + (ulong)offset);

	public void Store8(uint offset, byte value) => HostMemory.Write8(this.value + offset, value);

	public void Store16(uint offset, ushort value) => HostMemory.Write16(this.value + offset, value);

	public void Store32(uint offset, uint value) => HostMemory.Write32(this.value + offset, value);

	public void Store64(uint offset, ulong value) => HostMemory.Write64(this.value + offset, value);

	public static Pointer operator +(Pointer pointer, uint offset) => new Pointer(pointer.value + offset);

	public static Pointer operator +(Pointer pointer, long offset) => new Pointer(pointer.value + (ulong)offset);

	public static Pointer operator +(Pointer pointer, ulong offset) => new Pointer(pointer.value + offset);

	public static explicit operator ushort(Pointer pointer) => (ushort)pointer.value;

	public static explicit operator uint(Pointer pointer) => (uint)pointer.value;

	public static explicit operator ulong(Pointer pointer) => pointer.value;

	public static explicit operator Pointer(uint value) => new Pointer(value);

	public static explicit operator Pointer(ulong value) => new Pointer(value);

	public static bool operator ==(Pointer left, Pointer right) => left.value == right.value;

	public static bool operator !=(Pointer left, Pointer right) => left.value != right.value;

	public static bool operator >(Pointer left, Pointer right) => left.value > right.value;

	public static bool operator >=(Pointer left, Pointer right) => left.value >= right.value;

	public static bool operator <(Pointer left, Pointer right) => left.value < right.value;

	public static bool operator <=(Pointer left, Pointer right) => left.value <= right.value;

	public override bool Equals(object obj) => obj is Pointer other && this == other;

	public override int GetHashCode() => value.GetHashCode();
}

internal static class HostMemory
{
	private static readonly object Sync = new object();
	private static readonly Dictionary<ulong, byte> Bytes = new Dictionary<ulong, byte>();

	public static Action<ulong> BeforeRead8 { get; set; }

	public static Action<ulong> BeforeWrite8 { get; set; }

	public static byte Read8(ulong address)
	{
		BeforeRead8?.Invoke(address);
		lock (Sync)
			return Bytes.TryGetValue(address, out var value) ? value : (byte)0;
	}

	public static ushort Read16(ulong address)
	{
		BeforeRead8?.Invoke(address);
		lock (Sync)
			return (ushort)(Read8Unsafe(address) | Read8Unsafe(address + 1) << 8);
	}

	public static uint Read32(ulong address)
	{
		BeforeRead8?.Invoke(address);
		lock (Sync)
			return Read16Unsafe(address) | (uint)Read16Unsafe(address + 2) << 16;
	}

	public static ulong Read64(ulong address)
	{
		BeforeRead8?.Invoke(address);
		lock (Sync)
			return Read32Unsafe(address) | (ulong)Read32Unsafe(address + 4) << 32;
	}

	public static void Write8(ulong address, byte value)
	{
		BeforeWrite8?.Invoke(address);
		lock (Sync)
			Bytes[address] = value;
	}

	public static void Write16(ulong address, ushort value)
	{
		lock (Sync)
		{
			Write8Unsafe(address, (byte)value);
			Write8Unsafe(address + 1, (byte)(value >> 8));
		}
	}

	public static void Write32(ulong address, uint value)
	{
		lock (Sync)
		{
			Write16Unsafe(address, (ushort)value);
			Write16Unsafe(address + 2, (ushort)(value >> 16));
		}
	}

	public static void Write64(ulong address, ulong value)
	{
		lock (Sync)
		{
			Write32Unsafe(address, (uint)value);
			Write32Unsafe(address + 4, (uint)(value >> 32));
		}
	}

	private static byte Read8Unsafe(ulong address) => Bytes.TryGetValue(address, out var value) ? value : (byte)0;

	private static ushort Read16Unsafe(ulong address) => (ushort)(Read8Unsafe(address) | Read8Unsafe(address + 1) << 8);

	private static uint Read32Unsafe(ulong address) => Read16Unsafe(address) | (uint)Read16Unsafe(address + 2) << 16;

	private static void Write8Unsafe(ulong address, byte value)
	{
		BeforeWrite8?.Invoke(address);
		Bytes[address] = value;
	}

	private static void Write16Unsafe(ulong address, ushort value)
	{
		Write8Unsafe(address, (byte)value);
		Write8Unsafe(address + 1, (byte)(value >> 8));
	}

	private static void Write32Unsafe(ulong address, uint value)
	{
		Write16Unsafe(address, (ushort)value);
		Write16Unsafe(address + 2, (ushort)(value >> 16));
	}
}
