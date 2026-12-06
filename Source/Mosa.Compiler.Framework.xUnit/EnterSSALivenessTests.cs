// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.Framework.Stages;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class EnterSSALivenessTests
{
	[Fact]
	public void PropagatesAcrossLoopsAndDisconnectedBlocksButStopsAtDefinitions()
	{
		var blocks = new BasicBlocks();
		var entry = blocks.CreateBlock();
		var header = blocks.CreateBlock();
		var body = blocks.CreateBlock();
		var exit = blocks.CreateBlock();
		var disconnected = blocks.CreateBlock();
		var registers = new VirtualRegisters(true);
		var value = registers.Allocate32();
		var other = registers.Allocate32();

		Link(entry, header);
		Link(header, body);
		Link(body, header);
		Link(body, body);
		Link(header, exit);
		Link(disconnected, disconnected);
		entry.AfterFirst.SetInstruction(IR.Move32, value, Operand.Constant32_0);
		body.AfterFirst.SetInstruction(IR.Add32, value, value, other);
		exit.AfterFirst.SetInstruction(IR.Move32, registers.Allocate32(), value);
		disconnected.AfterFirst.SetInstruction(IR.Move32, registers.Allocate32(), other);

		var live = ComputeLiveIn(blocks);

		Assert.True(live[entry].SetEquals(new[] { other }));
		Assert.True(live[header].SetEquals(new[] { value, other }));
		Assert.True(live[body].SetEquals(new[] { value, other }));
		Assert.True(live[exit].SetEquals(new[] { value }));
		Assert.True(live[disconnected].SetEquals(new[] { other }));
	}

	[Fact]
	public void SecondResultKillsSuccessorUseWhileInputsRemainLive()
	{
		var blocks = new BasicBlocks();
		var producer = blocks.CreateBlock();
		var consumer = blocks.CreateBlock();
		var registers = new VirtualRegisters(true);
		var input = registers.Allocate32();
		var result = registers.Allocate32();
		var carry = registers.Allocate32();
		Link(producer, consumer);
		new Context(producer.AfterFirst).SetInstruction2(IR.AddCarryOut32, result, carry, input, Operand.Constant32_1);
		consumer.AfterFirst.SetInstruction(IR.Add32, registers.Allocate32(), result, carry);

		var live = ComputeLiveIn(blocks);

		Assert.True(live[producer].SetEquals(new[] { input }));
		Assert.True(live[consumer].SetEquals(new[] { result, carry }));
	}

	[Fact]
	public void WorklistMatchesSweepSolverForVariedControlFlowAndInstructionOrder()
	{
		var random = new Random(12345);
		for (var sample = 0; sample < 150; sample++)
		{
			var blocks = new BasicBlocks();
			var registers = new VirtualRegisters(true);
			var operands = Enumerable.Range(0, 8).Select(_ => registers.Allocate32()).ToArray();
			var use = new Dictionary<BasicBlock, HashSet<Operand>>();
			var def = new Dictionary<BasicBlock, HashSet<Operand>>();
			var count = random.Next(1, 16);
			for (var i = 0; i < count; i++)
			{
				var block = blocks.CreateBlock();
				var useSet = new HashSet<Operand>();
				var defSet = new HashSet<Operand>();
				var context = new Context(block.AfterFirst);
				for (var j = 0; j < 5; j++)
				{
					var input = operands[random.Next(operands.Length)];
					var result = operands[random.Next(operands.Length)];
					if (j == 0)
						context.SetInstruction(IR.Move32, result, input);
					else
						context.AppendInstruction(IR.Move32, result, input);
					if (!defSet.Contains(input))
						useSet.Add(input);
					defSet.Add(result);
				}
				use.Add(block, useSet);
				def.Add(block, defSet);
			}

			foreach (var block in blocks)
			{
				foreach (var next in blocks)
				{
					if (random.Next(8) == 0)
						Link(block, next);
				}
			}

			var expected = blocks.ToDictionary(block => block, _ => new HashSet<Operand>());
			bool changed;
			do
			{
				changed = false;
				foreach (var block in blocks)
				{
					var nextIn = new HashSet<Operand>(use[block]);
					foreach (var next in block.NextBlocks)
					{
						var propagated = new HashSet<Operand>(expected[next]);
						propagated.ExceptWith(def[block]);
						nextIn.UnionWith(propagated);
					}
					if (!expected[block].SetEquals(nextIn))
					{
						expected[block] = nextIn;
						changed = true;
					}
				}
			}
			while (changed);

			var actual = ComputeLiveIn(blocks);
			foreach (var block in blocks)
				Assert.True(expected[block].SetEquals(actual[block]), $"Sample {sample}, block {block}");
		}
	}

	private static void Link(BasicBlock from, BasicBlock to)
	{
		from.NextBlocks.Add(to);
		to.PreviousBlocks.Add(from);
	}

	private static Dictionary<BasicBlock, HashSet<Operand>> ComputeLiveIn(BasicBlocks blocks)
	{
		var stage = new EnterSSAStage();
		var stageType = typeof(EnterSSAStage);
		typeof(BaseMethodCompilerStage).GetProperty("BasicBlocks", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, blocks);
		stageType.GetField("liveIn", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, new Dictionary<BasicBlock, HashSet<Operand>>());
		stageType.GetMethod("ComputeLiveIn", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stage, null);
		return (Dictionary<BasicBlock, HashSet<Operand>>)stageType.GetField("liveIn", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(stage);
	}
}
