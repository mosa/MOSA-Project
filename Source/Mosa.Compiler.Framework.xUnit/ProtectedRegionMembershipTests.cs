// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Analysis;
using Mosa.Compiler.Framework.Transforms.BasicBlocks;
using Mosa.Compiler.MosaTypeSystem;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class ProtectedRegionMembershipTests
{
	[Fact]
	public void ClauseSetIsImmutableAndSupportsNestedMembership()
	{
		var outer = ProtectedRegionClauseSet.Empty.Add(0);
		var nested = outer.Add(2).Add(1);

		Assert.Equal(1, outer.Count);
		Assert.True(outer.Contains(0));
		Assert.False(outer.Contains(1));
		Assert.Equal(3, nested.Count);
		Assert.True(nested.Contains(0));
		Assert.True(nested.Contains(1));
		Assert.True(nested.Contains(2));
		Assert.Same(nested, nested.Add(1));
		Assert.Equal(nested, ProtectedRegionClauseSet.Empty.Add(2).Add(0).Add(1));
	}

	[Fact]
	public void ProtectedRegionUsesOnlyExplicitMembership()
	{
		var blocks = new BasicBlocks();
		var natural = blocks.CreateBlock(10);
		var generated = blocks.CreateBlock();
		var outside = blocks.CreateBlock(30);
		var handler = new MosaExceptionHandler(ExceptionHandlerType.Finally, 0, 20, 40, 50, null, null);
		natural.ProtectedRegionClauses = ProtectedRegionClauseSet.Empty.Add(0);
		generated.ProtectedRegionClauses = ProtectedRegionClauseSet.Empty;
		outside.ProtectedRegionClauses = ProtectedRegionClauseSet.Empty;
		natural.NextBlocks.Add(generated);
		generated.NextBlocks.Add(outside);
		outside.PreviousBlocks.Add(generated);

		var region = new ProtectedRegion(blocks, handler, 0);

		Assert.Single(region.HandlerBlocks);
		Assert.Contains(natural, region.HandlerBlocks);
		Assert.DoesNotContain(generated, region.HandlerBlocks);
		Assert.DoesNotContain(outside, region.HandlerBlocks);
	}

	[Fact]
	public void GeneratedBlockInheritsSourceMembership()
	{
		var blocks = new BasicBlocks();
		var source = blocks.CreateBlock(10);
		source.ProtectedRegionClauses = ProtectedRegionClauseSet.Empty.Add(0).Add(2);
		var context = new Context(source.AfterFirst);
		context.SetInstruction(IR.Nop);
		var transform = new Transform { BasicBlocks = blocks };

		var generated = transform.CreateNewBlockContexts(1, context.Label, source)[0].Block;

		Assert.Same(source.ProtectedRegionClauses, generated.ProtectedRegionClauses);
	}

	[Fact]
	public void MergeRejectsDifferentProtectedMembership()
	{
		var blocks = new BasicBlocks();
		var source = blocks.CreateBlock();
		var target = blocks.CreateBlock();
		var exit = blocks.CreateEpilogueBlock();
		new Context(source).AppendInstruction(IR.Jmp, target);
		new Context(target).AppendInstruction(IR.Jmp, exit);
		source.ProtectedRegionClauses = ProtectedRegionClauseSet.Empty.Add(0);
		target.ProtectedRegionClauses = ProtectedRegionClauseSet.Empty;
		var methodCompiler = (MethodCompiler)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		typeof(MethodCompiler).GetProperty(nameof(MethodCompiler.HasProtectedRegions)).SetValue(methodCompiler, true);
		typeof(MethodCompiler).GetProperty(nameof(MethodCompiler.IsInSSAForm)).SetValue(methodCompiler, false);
		var transform = new Transform { BasicBlocks = blocks };
		typeof(Transform).GetProperty(nameof(Transform.MethodCompiler)).SetValue(transform, methodCompiler);

		var merged = MergeBlocks.Instance.Process(transform);

		Assert.Equal(0, merged);
		Assert.Same(target, source.NextBlocks[0]);
	}
}
