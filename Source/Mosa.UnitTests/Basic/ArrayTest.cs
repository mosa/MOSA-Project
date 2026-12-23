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
