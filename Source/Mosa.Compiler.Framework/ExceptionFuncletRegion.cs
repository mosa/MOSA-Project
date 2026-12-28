// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework;

/// <summary>
/// Identifies the native blocks that form an exception filter funclet.
/// </summary>
public sealed class ExceptionFuncletRegion
{
	public ExceptionFuncletRegion(int clauseIndex, BasicBlock entryBlock)
	{
		ClauseIndex = clauseIndex;
		EntryBlock = entryBlock;
	}

	public int ClauseIndex { get; }
	public BasicBlock EntryBlock { get; }
	public List<BasicBlock> ReturnBlocks { get; } = new();
}
