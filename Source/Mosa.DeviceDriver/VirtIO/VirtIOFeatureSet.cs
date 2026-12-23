// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;

namespace Mosa.DeviceDriver.VirtIO;

/// <summary>
/// A transport-neutral set of VirtIO feature bits.
/// </summary>
public sealed class VirtIOFeatureSet
{
	private readonly uint[] words;

	public VirtIOFeatureSet(uint wordCount = 2)
	{
		if (wordCount == 0)
			throw new ArgumentOutOfRangeException(nameof(wordCount));

		words = new uint[wordCount];
	}

	public uint WordCount => (uint)words.Length;

	public bool IsSet(uint bit)
	{
		GetWord(bit, out var index, out var mask);
		return (words[index] & mask) != 0;
	}

	public void Set(uint bit)
	{
		GetWord(bit, out var index, out var mask);
		words[index] |= mask;
	}

	public void Clear(uint bit)
	{
		GetWord(bit, out var index, out var mask);
		words[index] &= ~mask;
	}

	public uint ReadWord(uint index) => index < words.Length ? words[index] : 0;

	public void WriteWord(uint index, uint value)
	{
		if (index >= words.Length)
			throw new ArgumentOutOfRangeException(nameof(index));

		words[index] = value;
	}

	public void Intersect(VirtIOFeatureSet other)
	{
		if (other == null)
			throw new ArgumentNullException(nameof(other));

		var count = Math.Min(words.Length, other.words.Length);
		for (var index = 0; index < words.Length; index++)
			words[index] = index < count ? words[index] & other.words[index] : 0;
	}

	private void GetWord(uint bit, out uint index, out uint mask)
	{
		index = bit >> 5;
		if (index >= words.Length)
			throw new ArgumentOutOfRangeException(nameof(bit));

		mask = 1u << (int)(bit & 31);
	}
}
