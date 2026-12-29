// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Stages;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class ExceptionFuncletRegionTests
{
	[Fact]
	public void RejectsGeneratedBlocksWithoutExplicitOwnership()
	{
		var blocks = new BasicBlocks();
		var entry = blocks.CreateBlock(10);
		var generated = blocks.CreateBlock(-1, 20);
		var outside = blocks.CreateBlock(-1, 100);
		var funclet = CreateFunclet(blocks, entry);

		entry.NextBlocks.Add(generated);
		generated.NextBlocks.Add(outside);

		var owned = ProtectedRegionLayoutStage.CollectFuncletBlocks(funclet, blocks);

		Assert.Single(owned);
		Assert.Contains(entry, owned);
		Assert.DoesNotContain(generated, owned);
		Assert.DoesNotContain(outside, owned);
	}

	[Fact]
	public void StopsAtEachRecordedReturn()
	{
		var blocks = new BasicBlocks();
		var entry = blocks.CreateBlock(10);
		var firstReturn = blocks.CreateBlock(20);
		var secondReturn = blocks.CreateBlock(30);
		var afterReturn = blocks.CreateBlock(40);
		var funclet = new ExceptionFuncletRegion(2, entry.AfterFirst, 0, 100);
		funclet.OwnedBlocks.Add(entry);

		foreach (var block in new[] { entry, firstReturn, secondReturn })
		{
			block.ExceptionFilterOwnershipKnown = true;
			block.ExceptionFilterClauseIndex = 2;
			funclet.OwnedBlocks.Add(block);
		}

		afterReturn.ExceptionFilterOwnershipKnown = true;
		afterReturn.ExceptionFilterClauseIndex = 2;
		entry.NextBlocks.Add(firstReturn);
		entry.NextBlocks.Add(secondReturn);
		firstReturn.NextBlocks.Add(afterReturn);
		secondReturn.NextBlocks.Add(afterReturn);
		funclet.ReturnInstructions.Add(firstReturn.AfterFirst);
		funclet.ReturnInstructions.Add(secondReturn.AfterFirst);

		var owned = ProtectedRegionLayoutStage.CollectFuncletBlocks(funclet, blocks);

		Assert.Equal(3, owned.Count);
		Assert.DoesNotContain(afterReturn, owned);
	}

	[Fact]
	public void StopsAtThrowTerminationWithoutNormalFilterReturn()
	{
		var blocks = new BasicBlocks();
		var entry = blocks.CreateBlock(10);
		var throwBlock = blocks.CreateBlock(20);
		var outside = blocks.CreateBlock(30);
		var funclet = CreateFunclet(blocks, entry);
		funclet.OwnedBlocks.Add(throwBlock);
		funclet.ReturnInstructions.Add(throwBlock.AfterFirst);

		throwBlock.ExceptionFilterOwnershipKnown = true;
		throwBlock.ExceptionFilterClauseIndex = 3;
		outside.ExceptionFilterOwnershipKnown = true;
		outside.ExceptionFilterClauseIndex = 3;
		entry.NextBlocks.Add(throwBlock);
		throwBlock.NextBlocks.Add(outside);

		var owned = ProtectedRegionLayoutStage.CollectFuncletBlocks(funclet, blocks);

		Assert.Equal(2, owned.Count);
		Assert.Contains(entry, owned);
		Assert.Contains(throwBlock, owned);
		Assert.DoesNotContain(outside, owned);
	}

	[Fact]
	public void RejectsKnownBlockOwnedByAnotherFilter()
	{
		var blocks = new BasicBlocks();
		var entry = blocks.CreateBlock(10);
		var otherFilter = blocks.CreateBlock(20);
		var funclet = new ExceptionFuncletRegion(1, entry.AfterFirst, 0, 100);
		funclet.OwnedBlocks.Add(entry);

		entry.ExceptionFilterOwnershipKnown = true;
		entry.ExceptionFilterClauseIndex = 1;
		otherFilter.ExceptionFilterOwnershipKnown = true;
		otherFilter.ExceptionFilterClauseIndex = 2;
		entry.NextBlocks.Add(otherFilter);

		var owned = ProtectedRegionLayoutStage.CollectFuncletBlocks(funclet, blocks);

		Assert.Single(owned);
		Assert.Contains(entry, owned);
	}

	[Fact]
	public void ReturnInstructionTracksItsBlockAfterSplit()
	{
		var blocks = new BasicBlocks();
		var entry = blocks.CreateBlock(10);
		var originalReturn = blocks.CreateBlock(20);
		var outside = blocks.CreateBlock(30);
		var loadInstruction = originalReturn.AfterFirst;
		loadInstruction.SetInstruction(IR.LoadManagedPointer);
		var returnInstruction = new Node(IR.ExceptionFuncletReturn);
		loadInstruction.Insert(returnInstruction);
		var funclet = CreateFunclet(blocks, entry);
		funclet.ReturnInstructions.Add(returnInstruction);
		originalReturn.ExceptionFilterOwnershipKnown = true;
		originalReturn.ExceptionFilterClauseIndex = 3;
		outside.ExceptionFilterOwnershipKnown = true;
		outside.ExceptionFilterClauseIndex = 3;
		entry.NextBlocks.Add(originalReturn);
		originalReturn.NextBlocks.Add(outside);

		var continuation = blocks.CreateBlock(-1, originalReturn.Label);
		continuation.ExceptionFilterOwnershipKnown = true;
		continuation.ExceptionFilterClauseIndex = 3;
		loadInstruction.Split(continuation);
		originalReturn.NextBlocks.Clear();
		originalReturn.NextBlocks.Add(continuation);
		continuation.NextBlocks.Add(outside);

		var owned = ProtectedRegionLayoutStage.CollectFuncletBlocks(funclet, blocks);

		Assert.Equal(3, owned.Count);
		Assert.Contains(continuation, owned);
		Assert.DoesNotContain(outside, owned);
	}

	private static ExceptionFuncletRegion CreateFunclet(BasicBlocks blocks, BasicBlock entry)
	{
		entry.ExceptionFilterOwnershipKnown = true;
		entry.ExceptionFilterClauseIndex = 3;
		var funclet = new ExceptionFuncletRegion(3, entry.AfterFirst, 0, 50);
		funclet.OwnedBlocks.Add(entry);
		return funclet;
	}
}
