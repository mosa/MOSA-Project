// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.ARM32.Stages;
using Mosa.Compiler.Framework.Linker;
using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Compiler.ARM32.xUnit;

public sealed class CpuGenerationIntegrationTests
{
	private const CpuFeature Modern = CpuFeature.MovwMovt | CpuFeature.SdivUdiv | CpuFeature.Clrex | CpuFeature.Barriers | CpuFeature.Neon;

	[Theory]
	[InlineData("Base", CpuFeature.None)]
	[InlineData("Modern", Modern)]
	public void GenerationMapsToExpectedFeatures(string generation, CpuFeature expected)
	{
		Assert.Equal(expected, new Architecture().GetTargetCpuFeatures(new MosaSettings { CpuGeneration = generation }));
	}

	[Fact]
	public void DefaultGenerationIsModern()
	{
		Assert.Equal(Modern, new Architecture().GetTargetCpuFeatures(new MosaSettings()));
	}

	[Theory]
	[InlineData("Core2")]
	[InlineData("SandyBridge")]
	[InlineData("Haswell")]
	[InlineData("invalid")]
	public void InvalidGenerationIsRejected(string generation)
	{
		var error = Assert.Throws<ArgumentException>(() => new Architecture().GetTargetCpuFeatures(new MosaSettings { CpuGeneration = generation }));

		Assert.Contains("Base, Modern", error.Message);
	}

	[Theory]
	[InlineData(0u)]
	[InlineData(0x12345678u)]
	[InlineData(0xFFFFFFFFu)]
	[InlineData(0x80000001u)]
	[InlineData(0xFFFF0000u)]
	public void BaseConstantSequenceProducesSameValue(uint value)
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var register = new PhysicalRegisters(true).Allocate32(CPURegister.R2);
		var context = new Context(block);
		context.AppendInstruction(ARM32.Movw, register, Operand.CreateConstant32(value & 0xFFFF));
		context.AppendInstruction(ARM32.Movt, register, register, Operand.CreateConstant32(value >> 16));

		Legalize(blocks, CpuFeature.None);
		var words = Emit(block);
		uint actual = 0;

		foreach (var word in words)
		{
			Assert.NotEqual(0x03000000u, word & 0x0FF00000u);
			Assert.NotEqual(0x03400000u, word & 0x0FF00000u);
			var immediate = word & 0xFF;
			var rotation = (int)((word >> 8) & 15) * 2;
			immediate = rotation == 0 ? immediate : (immediate >> rotation) | (immediate << (32 - rotation));
			switch (word & 0x0FE00000)
			{
				case 0x03A00000: actual = immediate; break;
				case 0x03800000: actual |= immediate; break;
				case 0x03C00000: actual &= ~immediate; break;
				default: throw new Xunit.Sdk.XunitException($"Unexpected instruction {word:X8}");
			}
		}

		Assert.Equal(value, actual);
	}

	[Fact]
	public void ModernPreservesOriginalConstantInstructions()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var register = new PhysicalRegisters(true).Allocate32(CPURegister.R2);
		var context = new Context(block);
		context.AppendInstruction(ARM32.Movw, register, Operand.CreateConstant32(0x5678));
		context.AppendInstruction(ARM32.Movt, register, register, Operand.CreateConstant32(0x1234));
		var before = Emit(block);

		Legalize(blocks, Modern);

		Assert.Equal(before, Emit(block));
		Assert.Equal(new uint[] { 0xE3052678, 0xE3412234 }, before);
	}

	[Fact]
	public void BaseReplacesBarriersAndClearsExclusiveInstructions()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var context = new Context(block);
		context.AppendInstruction(ARM32.Dmb);
		context.AppendInstruction(ARM32.Dsb);
		context.AppendInstruction(ARM32.Isb);
		context.AppendInstruction(ARM32.Clrex);

		Legalize(blocks, CpuFeature.None);

		Assert.Equal(new uint[] { 0xEE070FBA, 0xEE070F9A, 0xEE070F95, 0xE92D0003, 0xE24DD008, 0xE18D0F91, 0xE28DD008, 0xE8BD0003 }, Emit(block));
	}

	[Fact]
	public void BaseSymbolicConstantUsesRelocatedLiteral()
	{
		var blocks = new BasicBlocks();
		var block = blocks.CreateBlock();
		var register = new PhysicalRegisters(true).Allocate32(CPURegister.R2);
		var symbol = Operand.CreateLabel("target", true);
		symbol.Offset = 0x1234;
		var context = new Context(block);
		context.AppendInstruction(ARM32.Movw, register, symbol);
		context.AppendInstruction(ARM32.Movt, register, register, symbol);
		Legalize(blocks, CpuFeature.None);

		var compiler = (Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Framework.Compiler));
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.BaseAddress = 0x100000;
		SetCompilerProperty(compiler, "MosaSettings", settings);
		SetCompilerProperty(compiler, "Architecture", new Architecture());
		SetCompilerProperty(compiler, "LockMonitor", new LockMonitor(compiler));
		var linker = new MosaLinker(compiler);
		var target = linker.DefineSymbol("target", SectionKind.Text, 4, 4);
		linker.SetFirst(target);
		var code = linker.DefineSymbol("code", SectionKind.Text, 4, 0);
		var encoder = new OpcodeEncoder(32);
		_ = new CodeEmitter("code", linker, code.Stream, encoder);
		for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
			if (!node.IsEmptyOrNop)
				node.Instruction.Emit(node, encoder);

		Assert.Single(code.LinkRequests);
		linker.FinalizeLayout();
		var bytes = ((MemoryStream)code.Stream).ToArray();
		Assert.Equal(12, bytes.Length);
		Assert.Equal(0xE59F2000u, BitConverter.ToUInt32(bytes, 0));
		Assert.Equal(0xEA000000u, BitConverter.ToUInt32(bytes, 4));
		Assert.Equal((uint)target.VirtualAddress + 0x1234u, BitConverter.ToUInt32(bytes, 8));
	}

	private static void SetCompilerProperty(Framework.Compiler compiler, string name, object value)
	{
		typeof(Framework.Compiler).GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(compiler, value);
	}

	private static void Legalize(BasicBlocks blocks, CpuFeature features)
	{
		var compiler = (Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Framework.Compiler));
		typeof(Framework.Compiler).GetField("<CpuFeatures>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(compiler, features);
		var stage = new CpuFeatureLegalizationStage();
		typeof(BaseMethodCompilerStage).GetProperty("Compiler", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, compiler);
		typeof(BaseMethodCompilerStage).GetProperty("BasicBlocks", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(stage, blocks);
		typeof(CpuFeatureLegalizationStage).GetMethod("Run", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(stage, null);
	}

	private static uint[] Emit(BasicBlock block)
	{
		using var stream = new MemoryStream();
		var encoder = new OpcodeEncoder(32);
		var linker = (MosaLinker)RuntimeHelpers.GetUninitializedObject(typeof(MosaLinker));
		_ = new CodeEmitter("test", linker, stream, encoder);
		for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
			if (!node.IsEmptyOrNop)
				node.Instruction.Emit(node, encoder);

		var bytes = stream.ToArray();
		return Enumerable.Range(0, bytes.Length / 4).Select(index => BitConverter.ToUInt32(bytes, index * 4)).ToArray();
	}
}
