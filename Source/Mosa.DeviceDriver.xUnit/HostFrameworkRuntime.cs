// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Runtime;

/// <summary>
/// Host-test memory operations for linked production framework sources.
/// </summary>
public static class Internal
{
	public static void MemoryCopy(Pointer destination, Pointer source, uint count)
	{
		if (count == 0)
			return;
		var temporary = new byte[count];
		for (var index = 0u; index < count; index++)
			temporary[index] = source.Load8(index);
		for (var index = 0u; index < count; index++)
			destination.Store8(index, temporary[index]);
	}

	public static void MemorySet(Pointer destination, byte value, uint count)
	{
		for (var index = 0u; index < count; index++)
			destination.Store8(index, value);
	}

	public static void MemorySet(Pointer destination, ushort value, uint count)
	{
		for (var index = 0u; index < count; index += 2)
			destination.Store16(index, value);
	}

	public static void MemorySet(Pointer destination, uint value, uint count)
	{
		for (var index = 0u; index < count; index += 4)
			destination.Store32(index, value);
	}

	public static void MemorySet_4(Pointer destination, byte value) => destination.Store32(0, value * 0x01010101u);

	public static void MemorySet_8(Pointer destination, byte value)
	{
		var word = value * 0x0101010101010101UL;
		destination.Store64(0, word);
	}

	public static void MemorySet_12(Pointer destination, byte value)
	{
		var word = value * 0x0101010101010101UL;
		destination.Store64(0, word);
		destination.Store64(4, word);
	}

	public static void MemorySet_16(Pointer destination, byte value)
	{
		var word = value * 0x0101010101010101UL;
		destination.Store64(0, word);
		destination.Store64(8, word);
	}

	public static void MemorySet_24(Pointer destination, byte value)
	{
		var word = value * 0x0101010101010101UL;
		destination.Store64(0, word);
		destination.Store64(8, word);
		destination.Store64(16, word);
	}

	public static void MemorySet_32(Pointer destination, byte value)
	{
		var word = value * 0x0101010101010101UL;
		destination.Store64(0, word);
		destination.Store64(8, word);
		destination.Store64(16, word);
		destination.Store64(24, word);
	}

	public static void MemorySet_48(Pointer destination, byte value)
	{
		var word = value * 0x0101010101010101UL;
		destination.Store64(0, word);
		destination.Store64(8, word);
		destination.Store64(16, word);
		destination.Store64(24, word);
		destination.Store64(32, word);
		destination.Store64(40, word);
	}

	public static void MemorySet_64(Pointer destination, byte value)
	{
		var word = value * 0x0101010101010101UL;
		destination.Store64(0, word);
		destination.Store64(8, word);
		destination.Store64(16, word);
		destination.Store64(24, word);
		destination.Store64(32, word);
		destination.Store64(40, word);
		destination.Store64(48, word);
		destination.Store64(56, word);
	}
}
