// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework;

/// <summary>
/// Helpers for computing the code ranges over which a stack slot holds a live GC root.
/// </summary>
public static class GCStackRangeCalculator
{
	/// <summary>
	/// Extends the end of a live range so that it covers every loop the range touches.
	/// A slot that is referenced inside a loop may be read again on the next iteration, so it must stay live
	/// up to the loop's backedge (where the backedge safepoint is located).
	/// </summary>
	/// <param name="start">Method-relative start offset of the range (inclusive).</param>
	/// <param name="end">Method-relative end offset of the range (exclusive).</param>
	/// <param name="loops">Loop spans as method-relative offsets: the loop header start and the backedge offset (inclusive).</param>
	/// <returns>The (possibly extended) exclusive end offset.</returns>
	public static int ExtendEndForLoops(int start, int end, IReadOnlyList<(int Start, int End)> loops)
	{
		bool changed;

		do
		{
			changed = false;

			foreach (var (loopStart, loopEnd) in loops)
			{
				// range [start, end) overlaps loop [loopStart, loopEnd]
				if (start > loopEnd || end <= loopStart)
					continue;

				if (end <= loopEnd)
				{
					end = loopEnd + 1;
					changed = true;
				}
			}
		} while (changed);

		return end;
	}
}
