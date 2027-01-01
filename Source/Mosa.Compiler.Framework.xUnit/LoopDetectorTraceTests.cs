// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Analysis;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class LoopDetectorTraceTests
{
	[Fact]
	public void DumpsSelfLoopWithNoPopulatedMembers()
	{
		var block = new BasicBlocks().CreateBlock();
		var trace = new TraceLog(TraceType.MethodDebug, null, "Loops");
		var loop = new Loop(block, block);

		LoopDetector.DumpLoops(trace, new List<Loop> { loop });

		Assert.Equal(new[] { $"Header: {block}", $"   Backedge: {block}", "   Members: " }, trace.Lines);
	}
}
