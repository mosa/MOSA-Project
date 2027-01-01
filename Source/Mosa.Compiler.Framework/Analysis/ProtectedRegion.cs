// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.MosaTypeSystem;

namespace Mosa.Compiler.Framework.Analysis;

public class ProtectedRegion
{
	public MosaExceptionHandler Handler { get; }

	public List<BasicBlock> HandlerBlocks { get; } = new List<BasicBlock>();

	private readonly int clauseIndex;

	public ProtectedRegion(BasicBlocks basicBlocks, MosaExceptionHandler exceptionHandler, int clauseIndex)
	{
		Handler = exceptionHandler;
		this.clauseIndex = clauseIndex;

		foreach (var block in basicBlocks)
		{
			if (block.ProtectedRegionClauses.Contains(clauseIndex))
				HandlerBlocks.Add(block);
		}
	}

	public void Finalize(BasicBlocks basicBlocks)
	{
		HandlerBlocks.Clear();
		foreach (var block in basicBlocks)
		{
			if (block.ProtectedRegionClauses.Contains(clauseIndex))
				HandlerBlocks.Add(block);
		}
	}

	public static List<ProtectedRegion> CreateProtectedRegions(BasicBlocks basicBlocks, IList<MosaExceptionHandler> exceptionHandlers)
	{
		var protectedRegions = new List<ProtectedRegion>(exceptionHandlers.Count);

		for (var clauseIndex = 0; clauseIndex < exceptionHandlers.Count; clauseIndex++)
		{
			var protectedRegion = new ProtectedRegion(basicBlocks, exceptionHandlers[clauseIndex], clauseIndex);
			protectedRegions.Add(protectedRegion);
		}

		return protectedRegions;
	}

	public static void FinalizeAll(BasicBlocks basicBlocks, List<ProtectedRegion> protectedRegions)
	{
		foreach (var region in protectedRegions)
		{
			region.Finalize(basicBlocks);
		}
	}
}
