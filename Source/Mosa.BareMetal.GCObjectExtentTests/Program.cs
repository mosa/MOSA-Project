// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;
using Mosa.Kernel.BareMetal.GC;
using Mosa.Runtime;
using Mosa.Runtime.Plug;

namespace Mosa.BareMetal.GCObjectExtentTests;

public static class Program
{
	[Plug("Mosa.Runtime.StartUp::BootOptions")]
	public static void SetBootOptions()
	{
		BootSettings.EnableDebugOutput = true;
	}

	public static void Main()
	{
		var passed = true;

		var emptyA = new EmptyClass();
		var emptyB = new EmptyClass();
		passed &= CheckPair(emptyA, emptyB);

		var byteA = new ByteClass { Value = 0x31 };
		var byteB = new ByteClass { Value = 0x42 };
		passed &= CheckPair(byteA, byteB);

		var wideA = new WideClass { Value = 0x1122334455667788 };
		var wideB = new WideClass { Value = 0x8877665544332211 };
		passed &= CheckPair(wideA, wideB);

		object boxedByteA = (byte)0x35;
		object boxedByteB = (byte)0x46;
		passed &= CheckPair(boxedByteA, boxedByteB);

		object boxedIntA = 0x12345678;
		object boxedIntB = 0x87654321;
		passed &= CheckPair(boxedIntA, boxedIntB);

		object boxedLongA = 0x1122334455667788L;
		object boxedLongB = 0x8877665544332211L;
		passed &= CheckPair(boxedLongA, boxedLongB);

		var emptyIntArray = new int[0];
		var oneIntArray = new int[1];
		var threeIntArray = new int[3];
		var nextIntArray = new int[1];
		passed &= CheckPair(emptyIntArray, oneIntArray);
		passed &= CheckPair(oneIntArray, threeIntArray);
		passed &= CheckPair(threeIntArray, nextIntArray);

		var emptyReferenceArray = new object[0];
		var oneReferenceArray = new object[1];
		var threeReferenceArray = new object[3];
		var nextReferenceArray = new object[1];
		passed &= CheckPair(emptyReferenceArray, oneReferenceArray);
		passed &= CheckPair(oneReferenceArray, threeReferenceArray);
		passed &= CheckPair(threeReferenceArray, nextReferenceArray);

		var emptyValueArray = new ReferenceValue[0];
		var oneValueArray = new ReferenceValue[1];
		var threeValueArray = new ReferenceValue[3];
		var nextValueArray = new ReferenceValue[1];
		passed &= CheckPair(emptyValueArray, oneValueArray);
		passed &= CheckPair(oneValueArray, threeValueArray);
		passed &= CheckPair(threeValueArray, nextValueArray);

		var emptyString = Internal.AllocateString(Intrinsic.GetStringType(), 0);
		var oneCharacterString = Internal.AllocateString(Intrinsic.GetStringType(), 1);
		var threeCharacterString = Internal.AllocateString(Intrinsic.GetStringType(), 3);
		var nextString = Internal.AllocateString(Intrinsic.GetStringType(), 1);
		passed &= CheckPointers(emptyString, oneCharacterString);
		passed &= CheckPointers(oneCharacterString, threeCharacterString);
		passed &= CheckPointers(threeCharacterString, nextString);
		passed &= CheckPhysicalPageAllocation();

		Debug.WriteLine(passed ? "##PASS##" : "##FAIL##");
		if (!passed)
			Debug.Fatal();

		while (true)
		{ }
	}

	private static bool CheckPair(object first, object second)
	{
		return CheckPointers(Intrinsic.GetObjectAddress(first), Intrinsic.GetObjectAddress(second));
	}

	private static bool CheckPointers(Pointer first, Pointer second)
	{
		return GCObject.GetNextBlock(first) == GCObject.GetBlockStart(second);
	}

	private static bool CheckPhysicalPageAllocation()
	{
		return CheckPhysicalPageAllocation(1, 0)
			&& CheckPhysicalPageAllocation(1, 1)
			&& CheckPhysicalPageAllocation(2, 2)
			&& CheckPhysicalPageAllocation(3, 3)
			&& CheckPhysicalPageAllocation(7, 5)
			&& CheckPhysicalPageAllocation(9, 8)
			&& CheckPhysicalPageAllocation(33, 32)
			&& CheckPhysicalPageAllocation(65, 64)
			&& CheckFragmentedPhysicalPageAllocation();
	}

	private static bool CheckPhysicalPageAllocation(uint count, uint alignment)
	{
		var usedPages = PageFrameAllocator.UsedPages;
		var pages = PageFrameAllocator.Allocate(count, alignment);
		var effectiveAlignment = alignment == 0 ? 1u : alignment;
		if (pages.ToUInt64() == 0 || PageFrameAllocator.ConvertToPageNumber(pages) % effectiveAlignment != 0 || PageFrameAllocator.UsedPages != usedPages + count)
			return false;

		PageFrameAllocator.Release(pages, count);
		return PageFrameAllocator.UsedPages == usedPages;
	}

	private static bool CheckFragmentedPhysicalPageAllocation()
	{
		var usedPages = PageFrameAllocator.UsedPages;
		var first = PageFrameAllocator.Allocate(2, 1);
		var hole = PageFrameAllocator.Allocate(2, 1);
		var last = PageFrameAllocator.Allocate(2, 1);

		PageFrameAllocator.Release(hole, 2);
		var aligned = PageFrameAllocator.Allocate(3, 3);
		var firstPage = PageFrameAllocator.ConvertToPageNumber(first);
		var lastPage = PageFrameAllocator.ConvertToPageNumber(last);
		var alignedPage = PageFrameAllocator.ConvertToPageNumber(aligned);
		var valid = alignedPage % 3 == 0 && PageFrameAllocator.UsedPages == usedPages + 7 &&
			(alignedPage + 3 <= firstPage || firstPage + 2 <= alignedPage) &&
			(alignedPage + 3 <= lastPage || lastPage + 2 <= alignedPage);

		PageFrameAllocator.Release(aligned, 3);
		PageFrameAllocator.Release(last, 2);
		PageFrameAllocator.Release(first, 2);
		return valid && PageFrameAllocator.UsedPages == usedPages;
	}

	private sealed class EmptyClass
	{ }

	private sealed class ByteClass
	{
		public byte Value;
	}

	private sealed class WideClass
	{
		public ulong Value;
	}

	private struct ReferenceValue
	{
		public object Reference;
		public int Value;
	}
}
