// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using Mosa.Runtime;
using Mosa.Runtime.Metadata;
using Mosa.Runtime.Plug;

namespace Mosa.Plug.Korlib.System;

// TODO: Implement properly for SZ arrays and multi dimensional arrays
public static class ArrayPlug
{
	// TODO: Fix!!!
	[Plug("System.Array::Copy")]
	internal static void Copy(Array sourceArray, int sourceIndex, Array destinationArray, int destinationIndex, int length, bool reliable)
	{
		var sourceArrayPtr = Intrinsic.GetObjectAddress<Array>(sourceArray);
		var destinationArrayPtr = Intrinsic.GetObjectAddress<Array>(destinationArray);

		// TODO: add more checks, allow type up-casting, add multi dimensional array support
		if (sourceArrayPtr.IsNull)
			throw new ArgumentNullException(nameof(sourceArrayPtr));

		if (destinationArrayPtr.IsNull)
			throw new ArgumentNullException(nameof(destinationArrayPtr));

		if (length < 0)
			throw new ArgumentOutOfRangeException(nameof(length));

		var sourceLength = GetArrayLength(sourceArrayPtr);
		var destinationLength = GetArrayLength(destinationArrayPtr);

		if (sourceIndex < 0 || sourceIndex > sourceLength || length > sourceLength - sourceIndex)
			throw new ArgumentOutOfRangeException(nameof(length));

		if (destinationIndex < 0 || destinationIndex > destinationLength || length > destinationLength - destinationIndex)
			throw new ArgumentOutOfRangeException(nameof(length));

		var sourceElementSize = GetElementSize(sourceArrayPtr);
		var destinationElementSize = GetElementSize(destinationArrayPtr);
		if (sourceElementSize != destinationElementSize)
			throw new ArgumentException("Array element sizes must match");
		var byteCount = GetByteCount(length, destinationElementSize);

		Mosa.Runtime.Internal.MemoryCopy(
			destinationArrayPtr + Pointer.Size + (uint)destinationIndex * destinationElementSize,
			sourceArrayPtr + Pointer.Size + (uint)sourceIndex * sourceElementSize,
			byteCount
		);
	}

	[Plug("System.Array::Clear")]
	internal static void Clear(Array array, int index, int length)
	{
		var arrayPtr = Intrinsic.GetObjectAddress<Array>(array);

		// TODO: add more checks, allow type up-casting, add multi dimensional array support
		if (arrayPtr.IsNull)
			throw new ArgumentNullException(nameof(arrayPtr));

		if (length < 0)
			throw new ArgumentOutOfRangeException(nameof(length));

		var sourceLength = GetArrayLength(arrayPtr);

		if (index < 0 || index > sourceLength || length > sourceLength - index)
			throw new ArgumentOutOfRangeException(nameof(length));

		var elementSize = GetElementSize(arrayPtr);
		var byteCount = GetByteCount(length, elementSize);

		Mosa.Runtime.Internal.MemoryClear(
			arrayPtr + Pointer.Size + (uint)index * elementSize,
			byteCount
		);
	}

	[Plug("System.Array::GetLength")]
	internal static int GetLength(IntPtr array, int dimension)
	{
		if (dimension != 0)
			throw new ArgumentOutOfRangeException(nameof(dimension));
		return GetArrayLength(new Pointer(array));
	}

	private static int GetArrayLength(Pointer array)
	{
		return Pointer.Size == 4 ? (int)array.Load32(0) : (int)array.Load64(0);
	}

	private static uint GetElementSize(Pointer array)
	{
		var type = new TypeDefinition(Mosa.Runtime.Internal.GetTypeDefinition(array));
		if (type.IsNull)
			throw new InvalidOperationException("Array type metadata is unavailable");
		// MetadataStage emits the element size in the array type's Size field.
		return type.Size;
	}

	private static uint GetByteCount(int length, uint elementSize)
	{
		if (elementSize == 0)
			throw new InvalidOperationException("Array element size is invalid");
		var byteCount = (ulong)(uint)length * elementSize;
		if (byteCount > uint.MaxValue)
			throw new ArgumentOutOfRangeException(nameof(length));
		return (uint)byteCount;
	}

	[Plug("System.Array::GetLowerBound")]
	internal static int GetLowerBound(IntPtr o, int dimension)
	{
		return 0; // TODO
	}

	[Plug("System.Array::IndexOf")]
	internal static int IndexOf(Array array, object value, int startIndex, int count)
	{
		return -1; // TODO
	}
}
