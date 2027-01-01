// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.BareMetal.Nova.Graphical;

internal sealed class StressRandomCycle
{
	private readonly uint[] remaining;
	private uint randomState;

	internal StressRandomCycle(int workers)
	{
		remaining = new uint[workers];
	}

	internal uint Start(uint seed)
	{
		randomState = seed != 0 ? seed : 0xA341316C;
		uint enabled = 0;
		for (var index = 0; index < remaining.Length; index++)
		{
			if ((NextRandom() & 1) != 0)
				enabled |= 1u << index;
			remaining[index] = 1 + NextRandom() % 5;
		}
		return enabled;
	}

	internal uint Advance(uint seconds)
	{
		uint changed = 0;
		for (var index = 0; index < remaining.Length; index++)
		{
			if (seconds < remaining[index])
			{
				remaining[index] -= seconds;
				continue;
			}
			changed |= 1u << index;
			remaining[index] = 1 + NextRandom() % 5;
		}
		return changed;
	}

	private uint NextRandom()
	{
		randomState ^= randomState << 13;
		randomState ^= randomState >> 17;
		randomState ^= randomState << 5;
		return randomState;
	}
}
