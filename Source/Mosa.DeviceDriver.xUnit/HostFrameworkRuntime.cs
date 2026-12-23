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
}
