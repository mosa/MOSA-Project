// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework;

/// <summary>
/// Identifies the native blocks that form an exception filter funclet.
/// </summary>
public sealed class ExceptionFuncletRegion
{
	public ExceptionFuncletRegion(int clauseIndex, Node entryInstruction, int filterStart, int filterEnd)
	{
		ClauseIndex = clauseIndex;
		EntryInstruction = entryInstruction;
		FilterStart = filterStart;
		FilterEnd = filterEnd;
	}

	public int ClauseIndex { get; }
	public Node EntryInstruction { get; }
	public int FilterStart { get; }
	public int FilterEnd { get; }
	public List<Node> ReturnInstructions { get; } = new();
	public HashSet<BasicBlock> OwnedBlocks { get; } = new();
}
