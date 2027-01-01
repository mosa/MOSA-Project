// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Transforms.BasicBlocks;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class MergeBlocksProtectedRegionTests
{
	[Theory]
	[InlineData(true, false, false)]
	[InlineData(true, true, true)]
	[InlineData(false, false, true)]
	public void PreservesOriginalBlocksInProtectedMethods(bool protectedMethod, bool compilerTarget, bool shouldMerge)
	{
		var blocks = new BasicBlocks();
		var source = blocks.CreateBlock();
		var target = compilerTarget ? blocks.CreateBlock() : blocks.CreateBlock(10);
		var exit = blocks.CreateEpilogueBlock();
		new Context(source).AppendInstruction(IR.Jmp, target);
		var targetContext = new Context(target);
		var result = new VirtualRegisters(true).Allocate32();
		targetContext.AppendInstruction(IR.Move32, result, Operand.Constant32_1);
		targetContext.AppendInstruction(IR.Jmp, exit);

		var methodCompiler = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));
		typeof(MethodCompiler).GetProperty(nameof(MethodCompiler.HasProtectedRegions)).SetValue(methodCompiler, protectedMethod);
		var transform = new Transform { BasicBlocks = blocks };
		typeof(Transform).GetProperty(nameof(Transform.MethodCompiler)).SetValue(transform, methodCompiler);

		var merged = MergeBlocks.Instance.Process(transform);

		Assert.Equal(shouldMerge ? 1 : 0, merged);
		Assert.Contains(shouldMerge ? exit : target, source.NextBlocks);
		Assert.Same(shouldMerge ? source : target, result.Definitions[0].Block);
	}
}
