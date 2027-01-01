// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Framework.Stages;
using Mosa.Compiler.MosaTypeSystem;
using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class ParameterPromotionStageTests
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void PromotesIRStoresAndLoadsWithoutCIL(bool is32Bit)
	{
		var (stage, blocks, parameters, registers) = CreateStage(is32Bit);
		var parameter = parameters.Allocate(PrimitiveType.Int64, ElementType.I8, "value", 8, 8);
		var start = blocks.PrologueBlock.NextBlocks[0];
		var context = new Context(start);
		context.AppendInstruction(IR.LoadParam64, registers.Allocate64(), parameter);
		var load = context.Node;
		context.AppendInstruction(IR.StoreParam64, null, parameter, Operand.Constant64_1);
		var store = context.Node;
		context.AppendInstruction(IR.LoadParam64, registers.Allocate64(), parameter);
		var reload = context.Node;
		context.AppendInstruction(IR.Jmp, start);

		Run(stage);

		Assert.Same(IR.Move64, load.Instruction);
		Assert.Same(IR.Move64, store.Instruction);
		Assert.Same(IR.Move64, reload.Instruction);
		Assert.True(store.Result.IsVirtualRegister);
		Assert.Same(store.Result, load.Operand1);
		Assert.Same(store.Result, reload.Operand1);
		var entry = Assert.Single(blocks.PrologueBlock.NextBlocks);
		Assert.NotSame(start, entry);
		Assert.Same(start, Assert.Single(entry.NextBlocks));
		Assert.Contains(start, start.NextBlocks);
		var initialization = Assert.Single(parameter.Uses);
		Assert.Same(IR.LoadParam64, initialization.Instruction);
		Assert.Same(entry, initialization.Block);
		Assert.Same(store.Result, initialization.Result);

		var blockCount = blocks.Count;
		Run(stage);
		Assert.Equal(blockCount, blocks.Count);
		Assert.Single(parameter.Uses);
	}

	[Fact]
	public void InitializesImmediatelyBeforeFirstUseInSingleBlock()
	{
		var (stage, blocks, parameters, registers) = CreateStage(true);
		var parameter = parameters.Allocate(PrimitiveType.Int32, ElementType.I4, "value", 8, 4);
		var start = blocks.PrologueBlock.NextBlocks[0];
		var context = new Context(start);
		context.AppendInstruction(IR.Add32, registers.Allocate32(), Operand.Constant32_1, Operand.Constant32_1);
		var preceding = context.Node;
		context.AppendInstruction(IR.StoreParam32, null, parameter, Operand.Constant32_1);
		var store = context.Node;
		context.AppendInstruction(IR.LoadParam32, registers.Allocate32(), parameter);

		Run(stage);

		var initialization = Assert.Single(parameter.Uses);
		Assert.Same(preceding, initialization.Previous);
		Assert.Same(store, initialization.Next);
		Assert.Same(IR.Move32, store.Instruction);
		Assert.Same(start, Assert.Single(blocks.PrologueBlock.NextBlocks));
	}

	[Fact]
	public void InitializesAtClosestCommonDominatorOfReadsAndWrites()
	{
		var (stage, blocks, parameters, registers) = CreateStage(true);
		var parameter = parameters.Allocate(PrimitiveType.Int32, ElementType.I4, "value", 8, 4);
		var start = blocks.PrologueBlock.NextBlocks[0];
		var branch = blocks.CreateBlock();
		var left = blocks.CreateBlock();
		var right = blocks.CreateBlock();
		new Context(start).AppendInstruction(IR.Jmp, branch);
		var context = new Context(branch);
		context.AppendInstruction(IR.Branch32, ConditionCode.Equal, null, Operand.Constant32_1, Operand.Constant32_1, left);
		var conditional = context.Node;
		context.AppendInstruction(IR.Jmp, right);
		new Context(left).AppendInstruction(IR.LoadParam32, registers.Allocate32(), parameter);
		new Context(right).AppendInstruction(IR.StoreParam32, null, parameter, Operand.Constant32_1);

		Run(stage);

		var initialization = Assert.Single(parameter.Uses);
		Assert.Same(branch, initialization.Block);
		Assert.Same(conditional, initialization.Next);
		Assert.Same(IR.LoadParam32, initialization.Instruction);
	}

	[Fact]
	public void KeepsInitializationInsideTheOnlyBranchThatUsesTheParameter()
	{
		var (stage, blocks, parameters, registers) = CreateStage(true);
		var parameter = parameters.Allocate(PrimitiveType.Int32, ElementType.I4, "value", 8, 4);
		var start = blocks.PrologueBlock.NextBlocks[0];
		var used = blocks.CreateBlock();
		var unused = blocks.CreateBlock();
		var context = new Context(start);
		context.AppendInstruction(IR.Branch32, ConditionCode.Equal, null, Operand.Constant32_1, Operand.Constant32_1, used);
		context.AppendInstruction(IR.Jmp, unused);
		context = new Context(used);
		context.AppendInstruction(IR.LoadParam32, registers.Allocate32(), parameter);
		var load = context.Node;
		context.AppendInstruction(IR.StoreParam32, null, parameter, Operand.Constant32_1);

		Run(stage);

		var initialization = Assert.Single(parameter.Uses);
		Assert.Same(used, initialization.Block);
		Assert.Same(load, initialization.Next);
		Assert.Same(start, Assert.Single(blocks.PrologueBlock.NextBlocks));
	}

	[Fact]
	public void MovesInitializationOutsideLoopContainingParameterUses()
	{
		var (stage, blocks, parameters, registers) = CreateStage(true);
		var parameter = parameters.Allocate(PrimitiveType.Int32, ElementType.I4, "value", 8, 4);
		var start = blocks.PrologueBlock.NextBlocks[0];
		var header = blocks.CreateBlock();
		var body = blocks.CreateBlock();
		new Context(start).AppendInstruction(IR.Jmp, header);
		new Context(header).AppendInstruction(IR.Jmp, body);
		var context = new Context(body);
		context.AppendInstruction(IR.LoadParam32, registers.Allocate32(), parameter);
		context.AppendInstruction(IR.StoreParam32, null, parameter, Operand.Constant32_1);
		context.AppendInstruction(IR.Jmp, header);

		Run(stage);

		var initialization = Assert.Single(parameter.Uses);
		Assert.Same(start, initialization.Block);
		Assert.Same(IR.Jmp, initialization.Next.Instruction);
		Assert.Same(header, Assert.Single(start.NextBlocks));
	}

	[Fact]
	public void DoesNotPromoteParameterWithUnreachableUse()
	{
		var (stage, blocks, parameters, registers) = CreateStage(true);
		var parameter = parameters.Allocate(PrimitiveType.Int32, ElementType.I4, "value", 8, 4);
		var start = blocks.PrologueBlock.NextBlocks[0];
		var unreachable = blocks.CreateBlock();
		new Context(start).AppendInstruction(IR.StoreParam32, null, parameter, Operand.Constant32_1);
		new Context(unreachable).AppendInstruction(IR.LoadParam32, registers.Allocate32(), parameter);

		Run(stage);

		Assert.Contains(parameter.Uses, use => use.Instruction == IR.StoreParam32);
		Assert.Contains(parameter.Uses, use => use.Instruction == IR.LoadParam32);
	}

	[Theory]
	[InlineData("address")]
	[InlineData("narrowLoad")]
	[InlineData("narrowStore")]
	[InlineData("otherOperand")]
	[InlineData("split")]
	public void RejectsObservableOrUnsupportedIRUses(string kind)
	{
		var (stage, blocks, parameters, registers) = CreateStage(true);
		var parameter = parameters.Allocate(PrimitiveType.Int64, ElementType.I8, "value", 8, 8);
		var context = new Context(blocks.PrologueBlock.NextBlocks[0]);
		context.AppendInstruction(IR.StoreParam64, null, parameter, Operand.Constant64_1);
		var store = context.Node;
		context.AppendInstruction(IR.LoadParam64, registers.Allocate64(), parameter);
		var load = context.Node;

		switch (kind)
		{
			case "address":
				context.AppendInstruction(IR.AddressOf, registers.AllocateManagedPointer(), parameter);
				break;
			case "narrowLoad":
				context.AppendInstruction(IR.LoadParam32, registers.Allocate32(), parameter);
				break;
			case "narrowStore":
				context.AppendInstruction(IR.StoreParam32, null, parameter, Operand.Constant32_1);
				break;
			case "otherOperand":
				context.AppendInstruction(IR.Add64, registers.Allocate64(), Operand.Constant64_1, parameter);
				break;
			case "split":
				parameters.SplitOperand(parameter);
				break;
		}

		Run(stage);

		Assert.Same(IR.StoreParam64, store.Instruction);
		Assert.Same(IR.LoadParam64, load.Instruction);
		Assert.Equal(2, blocks.Count);
	}

	[Theory]
	[InlineData("disabled")]
	[InlineData("protected")]
	[InlineData("ssa")]
	[InlineData("platform")]
	[InlineData("multipleHeads")]
	public void SkipsUnsupportedMethodStates(string kind)
	{
		var (stage, blocks, parameters, registers) = CreateStage(true);
		var parameter = parameters.Allocate(PrimitiveType.Int32, ElementType.I4, "value", 8, 4);
		var context = new Context(blocks.PrologueBlock.NextBlocks[0]);
		context.AppendInstruction(IR.StoreParam32, null, parameter, Operand.Constant32_1);
		var store = context.Node;
		var methodCompiler = (MethodCompiler)GetStageProperty(stage, "MethodCompiler");

		switch (kind)
		{
			case "disabled":
				((MosaSettings)GetStageProperty(stage, "MosaSettings")).BasicOptimizations = false;
				break;
			case "protected":
				typeof(MethodCompiler).GetProperty(nameof(MethodCompiler.HasProtectedRegions)).SetValue(methodCompiler, true);
				break;
			case "ssa":
				methodCompiler.IsInSSAForm = true;
				break;
			case "platform":
				methodCompiler.HasPlatformInstructions = true;
				break;
			case "multipleHeads":
				blocks.AddHeadBlock(blocks.CreateBlock());
				break;
		}

		var blockCount = blocks.Count;
		Run(stage);
		Assert.Same(IR.StoreParam32, store.Instruction);
		Assert.Equal(blockCount, blocks.Count);
	}

	[Fact]
	public void DoesNotPromoteReadOnlyOrNarrowParameters()
	{
		var (stage, blocks, parameters, registers) = CreateStage(true);
		var readOnly = parameters.Allocate(PrimitiveType.Int32, ElementType.I4, "readOnly", 8, 4);
		var narrow = parameters.Allocate(PrimitiveType.Int32, ElementType.U1, "narrow", 12, 1);
		var context = new Context(blocks.PrologueBlock.NextBlocks[0]);
		context.AppendInstruction(IR.LoadParam32, registers.Allocate32(), readOnly);
		var load = context.Node;
		context.AppendInstruction(IR.StoreParam8, null, narrow, Operand.Constant32_1);
		var store = context.Node;

		Run(stage);

		Assert.Same(IR.LoadParam32, load.Instruction);
		Assert.Same(IR.StoreParam8, store.Instruction);
		Assert.Equal(2, blocks.Count);
	}

	private static (ParameterPromotionStage Stage, BasicBlocks Blocks, Parameters Parameters, VirtualRegisters Registers) CreateStage(bool is32Bit)
	{
		var blocks = new BasicBlocks();
		var prologue = blocks.CreatePrologueBlock();
		var start = blocks.CreateStartBlock();
		new Context(prologue).AppendInstruction(IR.Jmp, start);
		var parameters = new Parameters(is32Bit);
		var registers = new VirtualRegisters(is32Bit);
		var methodCompiler = (MethodCompiler)RuntimeHelpers.GetUninitializedObject(typeof(MethodCompiler));

		SetCompilerField(methodCompiler, "BasicBlocks", blocks);
		SetCompilerField(methodCompiler, "Parameters", parameters);
		SetCompilerField(methodCompiler, "VirtualRegisters", registers);
		SetCompilerField(methodCompiler, "Is32BitPlatform", is32Bit);

		var stage = new ParameterPromotionStage();
		stage.Setup(methodCompiler, 0);
		typeof(BaseMethodCompilerStage).GetProperty("MosaSettings", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, new MosaSettings { BasicOptimizations = true });

		return (stage, blocks, parameters, registers);
	}

	private static void SetCompilerField(MethodCompiler compiler, string name, object value)
	{
		typeof(MethodCompiler).GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(compiler, value);
	}

	private static object GetStageProperty(ParameterPromotionStage stage, string name)
	{
		return typeof(BaseMethodCompilerStage).GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(stage);
	}

	private static void Run(ParameterPromotionStage stage)
	{
		typeof(ParameterPromotionStage).GetMethod("Run", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stage, null);
	}
}
