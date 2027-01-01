// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.Kernel.BareMetal.x64;

/// <summary>
/// Hardware-independent page bookkeeping for one contiguous physical DMA range.
/// Allocations may be released in any order and adjacent free pages coalesce naturally.
/// </summary>
public sealed class LimineDmaRange
{
	public const uint PageSize = 4096;
	private const uint ContinuationPage = uint.MaxValue;

	private readonly object sync = new object();
	private readonly uint[] pages;
	private readonly ulong end;

	public LimineDmaRange(ulong physicalAddress, ulong length)
	{
		if (physicalAddress == 0 || physicalAddress % PageSize != 0 || length < PageSize || length % PageSize != 0 || physicalAddress > ulong.MaxValue - length)
			throw new ArgumentOutOfRangeException(nameof(length));
		var pageCount = length / PageSize;
		if (pageCount > int.MaxValue)
			throw new ArgumentOutOfRangeException(nameof(length));
		PhysicalAddress = physicalAddress;
		Length = length;
		end = physicalAddress + length;
		pages = new uint[(int)pageCount];
	}

	public ulong PhysicalAddress { get; }

	public ulong Length { get; }

	public bool TryAllocate(uint size, uint alignment, out ulong physicalAddress, out uint mappedSize)
	{
		physicalAddress = 0;
		mappedSize = 0;
		var pageCount = GetPageCount(size, alignment);
		lock (sync)
		{
			for (var start = 0; start <= pages.Length - pageCount; start++)
			{
				var candidate = PhysicalAddress + (ulong)start * PageSize;
				if (candidate % alignment != 0 || !IsFree(start, pageCount))
					continue;
				pages[start] = (uint)pageCount;
				for (var index = 1; index < pageCount; index++)
					pages[start + index] = ContinuationPage;
				physicalAddress = candidate;
				mappedSize = checked((uint)pageCount * PageSize);
				return true;
			}
			return false;
		}
	}

	public void Release(ulong physicalAddress, uint mappedSize)
	{
		if (mappedSize == 0 || mappedSize % PageSize != 0 || physicalAddress % PageSize != 0)
			throw new ArgumentOutOfRangeException(nameof(mappedSize));
		lock (sync)
		{
			if (physicalAddress < PhysicalAddress || physicalAddress >= end)
				throw new ArgumentOutOfRangeException(nameof(physicalAddress));
			var start = (int)((physicalAddress - PhysicalAddress) / PageSize);
			var pageCount = pages[start];
			if (pageCount == 0 || pageCount == ContinuationPage || pageCount > (uint)(pages.Length - start))
				throw new InvalidOperationException("DMA range is not an active allocation");
			if (mappedSize != pageCount * PageSize)
				throw new ArgumentException("DMA mapped size does not match the allocation", nameof(mappedSize));
			for (var index = 1u; index < pageCount; index++)
				if (pages[start + index] != ContinuationPage)
					throw new InvalidOperationException("DMA allocation page state is corrupt");
			for (var index = 0u; index < pageCount; index++)
				pages[start + index] = 0;
		}
	}

	private bool IsFree(int start, int count)
	{
		for (var index = 0; index < count; index++)
			if (pages[start + index] != 0)
				return false;
		return true;
	}

	private static int GetPageCount(uint size, uint alignment)
	{
		if (size == 0)
			throw new ArgumentOutOfRangeException(nameof(size));
		if (alignment == 0 || (alignment & (alignment - 1)) != 0 || alignment > PageSize && alignment % PageSize != 0)
			throw new ArgumentOutOfRangeException(nameof(alignment));
		var rounded = ((ulong)size + PageSize - 1) & ~((ulong)PageSize - 1);
		if (rounded == 0 || rounded > uint.MaxValue)
			throw new ArgumentOutOfRangeException(nameof(size));
		var pageCount = rounded / PageSize;
		if (pageCount > int.MaxValue)
			throw new ArgumentOutOfRangeException(nameof(size));
		return (int)pageCount;
	}
}
