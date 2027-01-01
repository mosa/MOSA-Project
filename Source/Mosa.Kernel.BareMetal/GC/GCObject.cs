// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Runtime;
using Mosa.Runtime.Metadata;

namespace Mosa.Kernel.BareMetal.GC;

/// <summary>
/// Describes how a managed object occupies the GC heap.
///
/// A heap block (allocation) is laid out as:
///   - Object Header: hash (32-bit), lock and status (32-bit), TypeDefinition pointer (native)
///   - Payload: the object's fields, or for arrays and strings a native-sized length followed by the elements
///
/// Object references point to the first byte after the header. Every block size is rounded up to <see cref="Alignment"/>,
/// so the size of a block can always be derived from the object itself (no per-object size word is stored). This allows
/// the heap to be walked linearly.
/// </summary>
public static class GCObject
{
	/// <summary>
	/// The allocation granularity of the GC heap in bytes. Must be a power of two.
	/// </summary>
	public const uint Alignment = 8;

	/// <summary>
	/// The size of the object header in bytes.
	/// </summary>
	public static uint HeaderSize => 4u + 4u + (uint)Pointer.Size;

	/// <summary>
	/// Rounds a requested allocation size up to the heap's allocation granularity.
	/// Throws <see cref="OverflowException"/> when the aligned size cannot be represented.
	/// </summary>
	public static uint AlignSize(uint size)
	{
		if (size > uint.MaxValue - (Alignment - 1))
			Internal.ThrowOverflowException();

		return (size + (Alignment - 1)) & ~(Alignment - 1);
	}

	/// <summary>
	/// Gets the address of the start of the heap block (the object header) for an object reference.
	/// </summary>
	public static Pointer GetBlockStart(Pointer obj) => obj - HeaderSize;

	/// <summary>
	/// Gets the object reference for the heap block starting at the given address.
	/// </summary>
	public static Pointer GetObject(Pointer blockStart) => blockStart + HeaderSize;

	/// <summary>
	/// Gets the type definition of an object.
	/// </summary>
	public static TypeDefinition GetTypeDefinition(Pointer obj) => new TypeDefinition(obj.LoadPointer(-Pointer.Size));

	/// <summary>
	/// Gets the total size in bytes of the heap block (header, payload and alignment padding) occupied by an object.
	/// </summary>
	public static uint GetHeapSize(Pointer obj)
	{
		return GetHeapSize(obj, GetTypeDefinition(obj));
	}

	/// <summary>
	/// Gets the total size in bytes of the heap block occupied by an object with the specified type definition.
	/// </summary>
	public static uint GetHeapSize(Pointer obj, TypeDefinition type)
	{
		var payloadSize = GetPayloadSize(obj, type);
		if (payloadSize > uint.MaxValue - HeaderSize)
			Internal.ThrowOverflowException();

		return AlignSize(HeaderSize + payloadSize);
	}

	/// <summary>
	/// Gets the address of the heap block that follows the block of the specified object.
	/// </summary>
	public static Pointer GetNextBlock(Pointer obj)
	{
		return GetBlockStart(obj) + GetHeapSize(obj);
	}

	private static uint GetPayloadSize(Pointer obj, TypeDefinition type)
	{
		switch (type.TypeCode)
		{
			case TypeCode.String:
				return GetArrayPayloadSize(GetArrayLength(obj), sizeof(char));

			case TypeCode.SZArray:
			case TypeCode.Array:
				return GetArrayPayloadSize(GetArrayLength(obj), GetElementSize(type));

			default:
				return type.Size;
		}
	}

	private static uint GetArrayPayloadSize(uint length, uint elementSize)
	{
		var payloadSize = (ulong)Pointer.Size + (ulong)length * elementSize;
		if (payloadSize > uint.MaxValue)
			Internal.ThrowOverflowException();

		return (uint)payloadSize;
	}

	private static uint GetArrayLength(Pointer obj)
	{
		// Length is stored as a native-sized integer at the start of the payload (little endian)
		var length = obj.LoadPointer(0).ToUInt64();
		if (length > uint.MaxValue)
			Internal.ThrowOverflowException();

		return (uint)length;
	}

	/// <summary>
	/// For array types the compiler stores the size of one element in the type definition's size field.
	/// </summary>
	private static uint GetElementSize(TypeDefinition arrayType)
	{
		var size = arrayType.Size;

		return size == 0 ? (uint)Pointer.Size : size;
	}
}
