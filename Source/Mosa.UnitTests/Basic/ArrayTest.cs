// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.UnitTests.Basic;

public static class ArrayTest
{
	[MosaUnitTest]
	public static bool BoundsCheck()
	{
		var myArray = new int[1];
		try
		{
			myArray[1] = 20;
			return false;
		}
		catch (IndexOutOfRangeException)
		{
			return true;
		}
	}

	[MosaUnitTest]
	public static bool ClearBytesPreservesAdjacentElements()
	{
		var values = new byte[] { 1, 2, 3, 4, 5 };
		Array.Clear(values, 1, 2);
		return values[0] == 1 && values[1] == 0 && values[2] == 0 && values[3] == 4 && values[4] == 5;
	}

	[MosaUnitTest(0, 0)]
	[MosaUnitTest(0, 8)]
	[MosaUnitTest(1, 4)]
	[MosaUnitTest(2, 4)]
	[MosaUnitTest(3, 4)]
	[MosaUnitTest(4, 4)]
	[MosaUnitTest(1, 7)]
	public static bool ClearBytesAtVariousOffsets(int start, int count)
	{
		var values = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
		Array.Clear(values, start, count);

		for (var i = 0; i < values.Length; i++)
		{
			var expected = i >= start && i < start + count ? 0 : i + 1;
			if (values[i] != expected)
				return false;
		}

		return true;
	}

	[MosaUnitTest]
	public static bool ClearByteRangesAcrossWordBoundaries()
	{
		var values = new byte[40];

		for (var start = 0; start < 8; start++)
		{
			for (var count = 0; count <= 32; count++)
			{
				for (var i = 0; i < values.Length; i++)
					values[i] = 0xA5;

				Array.Clear(values, start, count);

				for (var i = 0; i < values.Length; i++)
				{
					var expected = i >= start && i < start + count ? 0 : 0xA5;
					if (values[i] != expected)
						return false;
				}
			}
		}

		return true;
	}

	[MosaUnitTest]
	public static bool ClearBooleansPreservesAdjacentElements()
	{
		var values = new bool[] { true, true, true, true, true };
		Array.Clear(values, 1, 3);
		return values[0] && !values[1] && !values[2] && !values[3] && values[4];
	}

	[MosaUnitTest]
	public static bool ClearValueTypesUsesElementSize()
	{
		var values = new ushort[] { 1, 2, 3, 4, 5 };
		Array.Clear(values, 1, 2);
		return values[0] == 1 && values[1] == 0 && values[2] == 0 && values[3] == 4 && values[4] == 5;
	}

	[MosaUnitTest]
	public static bool CopyBytesUsesElementSize()
	{
		var source = new byte[] { 9, 8, 7, 6, 5 };
		var destination = new byte[] { 1, 2, 3, 4, 5 };
		Array.Copy(source, 1, destination, 2, 2);
		return destination[0] == 1 && destination[1] == 2 && destination[2] == 8 && destination[3] == 7 && destination[4] == 5;
	}

	[MosaUnitTest(0)]
	[MosaUnitTest(1)]
	[MosaUnitTest(7)]
	[MosaUnitTest(8)]
	[MosaUnitTest(9)]
	[MosaUnitTest(15)]
	[MosaUnitTest(16)]
	[MosaUnitTest(17)]
	[MosaUnitTest(31)]
	[MosaUnitTest(32)]
	[MosaUnitTest(33)]
	[MosaUnitTest(63)]
	[MosaUnitTest(64)]
	[MosaUnitTest(65)]
	[MosaUnitTest(100)]
	[MosaUnitTest(1000)]
	[MosaUnitTest(4096)]
	public static bool CopyByteRanges(int count)
	{
		var source = new byte[count + 32];
		var destination = new byte[count + 32];

		for (var sourceOffset = 0; sourceOffset < 4; sourceOffset++)
		{
			for (var destinationOffset = 0; destinationOffset < 4; destinationOffset++)
			{
				for (var i = 0; i < source.Length; i++)
				{
					source[i] = CopyTestValue(i);
					destination[i] = 0xA5;
				}

				Array.Copy(source, sourceOffset, destination, destinationOffset, count);
				for (var i = 0; i < source.Length; i++)
				{
					if (source[i] != CopyTestValue(i))
						return false;

					var expected = i >= destinationOffset && i - destinationOffset < count
						? CopyTestValue(sourceOffset + i - destinationOffset) : (byte)0xA5;
					if (destination[i] != expected)
						return false;
				}
			}
		}

		for (var shift = 0; shift <= 9; shift++)
		{
			for (var direction = 0; direction < 2; direction++)
			{
				var sourceOffset = direction == 0 ? 8 : 8 + shift;
				var destinationOffset = direction == 0 ? 8 + shift : 8;

				for (var i = 0; i < source.Length; i++)
					source[i] = CopyTestValue(i);

				Array.Copy(source, sourceOffset, source, destinationOffset, count);
				for (var i = 0; i < source.Length; i++)
				{
					var expected = i >= destinationOffset && i - destinationOffset < count
						? CopyTestValue(sourceOffset + i - destinationOffset) : CopyTestValue(i);
					if (source[i] != expected)
						return false;
				}
			}
		}

		return true;
	}

	private static byte CopyTestValue(int index) => (byte)((index * 37 + 13) & 0xFF);

	[MosaUnitTest]
	public static bool FixedMemoryCopy_4() => FixedMemoryCopyPreservesBoundaries(4);

	[MosaUnitTest]
	public static bool FixedMemoryCopy_8() => FixedMemoryCopyPreservesBoundaries(8);

	[MosaUnitTest]
	public static bool FixedMemoryCopy_12() => FixedMemoryCopyPreservesBoundaries(12);

	[MosaUnitTest]
	public static bool FixedMemoryCopy_16() => FixedMemoryCopyPreservesBoundaries(16);

	[MosaUnitTest]
	public static bool FixedMemoryCopy_24() => FixedMemoryCopyPreservesBoundaries(24);

	[MosaUnitTest]
	public static bool FixedMemoryCopy_32() => FixedMemoryCopyPreservesBoundaries(32);

	[MosaUnitTest]
	public static bool FixedMemoryCopy_48() => FixedMemoryCopyPreservesBoundaries(48);

	[MosaUnitTest]
	public static bool FixedMemoryCopy_64() => FixedMemoryCopyPreservesBoundaries(64);

	private static bool FixedMemoryCopyPreservesBoundaries(int size)
	{
		var source = new byte[size + 10];
		var destination = new byte[size + 10];
		const int sourceOffset = 2;
		const int destinationOffset = 3;

		for (var i = 0; i < source.Length; i++)
			source[i] = (byte)((i * 29 + 17) & 0xFF);

		for (var i = 0; i < destination.Length; i++)
			destination[i] = 0xA5;

		Array.Copy(source, sourceOffset, destination, destinationOffset, size);

		for (var i = 0; i < source.Length; i++)
		{
			if (source[i] != (byte)((i * 29 + 17) & 0xFF))
				return false;
		}

		for (var i = 0; i < destination.Length; i++)
		{
			var expected = i >= destinationOffset && i - destinationOffset < size
				? (byte)(((sourceOffset + i - destinationOffset) * 29 + 17) & 0xFF)
				: (byte)0xA5;
			if (destination[i] != expected)
				return false;
		}

		return true;
	}

	[MosaUnitTest]
	public static bool GetLengthMatchesArrayLength()
	{
		var values = new int[3];
		return values.Length == 3 && values.GetLength(0) == 3;
	}

	[MosaUnitTest]
	public static bool ClearRejectsInvalidRanges()
	{
		var values = new byte[3];
		return RejectsClear(values, -1, 1) && RejectsClear(values, 2, 2) && RejectsClear(values, 0, -1) && RejectsClear(values, 4, 0);
	}

	private static bool RejectsClear(Array values, int index, int length)
	{
		try
		{
			Array.Clear(values, index, length);
			return false;
		}
		catch (ArgumentOutOfRangeException)
		{
			return true;
		}
	}

	//public static bool MultiDimensionalArray2D()
	//{
	//	var d = new int[5, 5];

	//	return true;
	//}

	//public static bool MultiDimensionalArray3D()
	//{
	//	var d = new int[5, 5, 5];

	//	return true;
	//}
}
