// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework.Stages;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class LoopInvariantCodeMotionStageTests
{
	[Fact]
	public void WorklistFindsReversedDependenciesInDefinitionOrder()
	{
		var blocks = new BasicBlocks();
		var outside = blocks.CreateBlock();
		var consumerBlock = blocks.CreateBlock();
		var producerBlock = blocks.CreateBlock();
		var registers = new VirtualRegisters(true);
		var external = registers.Allocate32();
		outside.AfterFirst.SetInstruction(IR.Move32, external, Operand.CreateConstant32(5));
		var first = registers.Allocate32();
		var second = registers.Allocate32();
		var third = registers.Allocate32();
		var result = registers.Allocate32();

		var consumer = consumerBlock.AfterFirst;
		consumer.SetInstruction(IR.Add32, result, second, third);
		var chain = new Context(consumer);
		chain.AppendInstruction(IR.Add32, third, first, first);
		var thirdNode = chain.Node;
		chain.AppendInstruction(IR.Add32, second, first, Operand.CreateConstant32(1));
		var secondNode = chain.Node;
		var firstNode = producerBlock.AfterFirst;
		firstNode.SetInstruction(IR.Add32, first, external, Operand.CreateConstant32(2));

		var loop = new Loop(consumerBlock, producerBlock);
		loop.AddNode(consumerBlock);
		loop.AddNode(producerBlock);
		var invariants = FindInvariants(loop);

		Assert.Equal(4, invariants.Count);
		Assert.Equal(0, invariants.IndexOf(firstNode));
		Assert.True(invariants.IndexOf(secondNode) < invariants.IndexOf(consumer));
		Assert.True(invariants.IndexOf(thirdNode) < invariants.IndexOf(consumer));
		Assert.Equal(3, invariants.IndexOf(consumer));
	}

	[Fact]
	public void WorklistDoesNotPromoteCyclesOrUsesOutsideLoop()
	{
		var blocks = new BasicBlocks();
		var header = blocks.CreateBlock();
		var outside = blocks.CreateBlock();
		var registers = new VirtualRegisters(true);
		var first = registers.Allocate32();
		var second = registers.Allocate32();
		var invariant = registers.Allocate32();
		var firstNode = header.AfterFirst;
		firstNode.SetInstruction(IR.Add32, first, second, Operand.CreateConstant32(1));
		var context = new Context(firstNode);
		context.AppendInstruction(IR.Add32, second, first, Operand.CreateConstant32(1));
		context.AppendInstruction(IR.Move32, invariant, Operand.CreateConstant32(5));
		var invariantNode = context.Node;
		outside.AfterFirst.SetInstruction(IR.Add32, registers.Allocate32(), invariant, Operand.CreateConstant32(1));
		var loop = new Loop(header, header);
		loop.AddNode(header);

		Assert.Equal(new[] { invariantNode }, FindInvariants(loop));
	}

	[Theory]
	[InlineData(false, false, false)]
	[InlineData(false, false, true)]
	[InlineData(false, true, false)]
	[InlineData(false, true, true)]
	[InlineData(true, false, false)]
	[InlineData(true, false, true)]
	[InlineData(true, true, false)]
	[InlineData(true, true, true)]
	public void IntegerDivisionAndRemainderAndTheirDependentsAreNotInvariant(bool is64, bool unsigned, bool remainder)
	{
		var blocks = new BasicBlocks();
		var header = blocks.CreateBlock();
		var registers = new VirtualRegisters(!is64);
		var value = is64 ? registers.Allocate64() : registers.Allocate32();
		var dependent = is64 ? registers.Allocate64() : registers.Allocate32();
		var one = is64 ? Operand.CreateConstant64(1) : Operand.CreateConstant32(1);
		var zero = is64 ? Operand.CreateConstant64(0) : Operand.CreateConstant32(0);
		var instruction = remainder
			? (unsigned ? (is64 ? IR.RemUnsigned64 : IR.RemUnsigned32) : (is64 ? IR.RemSigned64 : IR.RemSigned32))
			: (unsigned ? (is64 ? IR.DivUnsigned64 : IR.DivUnsigned32) : (is64 ? IR.DivSigned64 : IR.DivSigned32));
		var node = header.AfterFirst;
		node.SetInstruction(instruction, value, one, zero);
		var context = new Context(node);
		context.AppendInstruction(is64 ? IR.Add64 : IR.Add32, dependent, value, one);
		var loop = new Loop(header, header);
		loop.AddNode(header);

		Assert.Empty(FindInvariants(loop));
	}

	[Fact]
	public void InnerPreheaderRemainsInEnclosingLoopsAndConsumerIsNotHoisted()
	{
		var blocks = new BasicBlocks();
		var entry = blocks.CreateBlock();
		var grandHeader = blocks.CreateBlock();
		var outerHeader = blocks.CreateBlock();
		var innerHeader = blocks.CreateBlock();
		var innerBody = blocks.CreateBlock();
		var outerLatch = blocks.CreateBlock();
		var grandLatch = blocks.CreateBlock();
		var registers = new VirtualRegisters(true);
		var induction = registers.Allocate32();
		var next = registers.Allocate32();
		var innerValue = registers.Allocate32();
		var consumed = registers.Allocate32();
		var one = Operand.CreateConstant32(1);

		entry.AfterFirst.SetInstruction(IR.Jmp, grandHeader);
		grandHeader.AfterFirst.SetInstruction(IR.Jmp, outerHeader);
		var phi = outerHeader.AfterFirst;
		phi.SetInstruction(IR.Phi32, induction, Operand.CreateConstant32(0), next);
		phi.PhiBlocks = new List<BasicBlock> { grandHeader, outerLatch };
		new Context(phi).AppendInstruction(IR.Jmp, innerHeader);
		innerHeader.AfterFirst.SetInstruction(IR.Jmp, innerBody);
		var producer = innerBody.AfterFirst;
		producer.SetInstruction(IR.Add32, innerValue, induction, one);
		var innerContext = new Context(producer);
		innerContext.AppendInstruction(IR.Branch32, ConditionCode.Equal, null, induction, one, innerHeader);
		innerContext.AppendInstruction(IR.Jmp, outerLatch);
		var consumer = outerLatch.AfterFirst;
		consumer.SetInstruction(IR.Add32, consumed, innerValue, one);
		var outerContext = new Context(consumer);
		outerContext.AppendInstruction(IR.Add32, next, induction, one);
		outerContext.AppendInstruction(IR.Branch32, ConditionCode.Equal, null, induction, one, outerHeader);
		outerContext.AppendInstruction(IR.Jmp, grandLatch);
		grandLatch.AfterFirst.SetInstruction(IR.Jmp, grandHeader);

		var inner = new Loop(innerHeader, innerBody);
		inner.AddNode(innerHeader);
		inner.AddNode(innerBody);
		var outer = new Loop(outerHeader, outerLatch);
		outer.AddNode(outerHeader);
		outer.AddNode(innerHeader);
		outer.AddNode(innerBody);
		outer.AddNode(outerLatch);
		var grand = new Loop(grandHeader, grandLatch);
		grand.AddNode(grandHeader);
		grand.AddNode(outerHeader);
		grand.AddNode(innerHeader);
		grand.AddNode(innerBody);
		grand.AddNode(outerLatch);
		grand.AddNode(grandLatch);

		var stage = new LoopInvariantCodeMotionStage();
		var property = typeof(BaseMethodCompilerStage).GetProperty("BasicBlocks", BindingFlags.Instance | BindingFlags.NonPublic);
		property.SetValue(stage, blocks);
		var method = typeof(LoopInvariantCodeMotionStage).GetMethod("FindLoopInvariantInstructions", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(List<Loop>) }, null);
		method.Invoke(stage, new object[] { new List<Loop> { inner, outer, grand } });

		var preheader = innerValue.Definitions[0].Block;
		Assert.NotSame(innerBody, preheader);
		Assert.Contains(preheader, outer.LoopBlocks);
		Assert.Contains(preheader, grand.LoopBlocks);
		Assert.DoesNotContain(preheader, inner.LoopBlocks);
		Assert.Same(preheader, outerHeader.NextBlocks.Single());
		Assert.Same(outerLatch, consumer.Block);
		Assert.Same(innerValue, consumer.Operand1);
	}

	private static List<Node> FindInvariants(Loop loop)
	{
		var method = typeof(LoopInvariantCodeMotionStage).GetMethod("FindLoopInvariantInstructions", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(Loop) }, null);
		return (List<Node>)method.Invoke(new LoopInvariantCodeMotionStage(), new object[] { loop });
	}
}
