// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.ARM64;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework.Linker;
using Mosa.Utility.Configuration;
using Xunit;
using A64 = Mosa.Compiler.ARM64.ARM64;

namespace Mosa.Compiler.ARM64.xUnit;

public class FloatingPointEncodingTests
{
	internal static uint EmitWord(Node node)
	{
		var compiler = (Mosa.Compiler.Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Mosa.Compiler.Framework.Compiler));
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.BaseAddress = 0x1000;
		SetProperty(compiler, "MosaSettings", settings);
		SetProperty(compiler, "Architecture", new Architecture());
		SetProperty(compiler, "LockMonitor", new LockMonitor(compiler));
		var linker = new MosaLinker(compiler);
		var code = linker.DefineSymbol("code", SectionKind.Text, 1, 0);
		var encoder = new OpcodeEncoder(32);
		_ = new CodeEmitter("code", linker, code.Stream, encoder);
		node.Instruction.Emit(node, encoder);
		return BitConverter.ToUInt32(((MemoryStream)code.Stream).ToArray());
	}

	internal static void SetProperty(object instance, string name, object value)
	{
		instance.GetType().GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
	}

	[Fact]
	public void ArithmeticAndMoves_EncodeBothPrecisions()
	{
		var registers = new PhysicalRegisters(false);
		var s3 = registers.AllocateR4(CPURegister.d3);
		var s4 = registers.AllocateR4(CPURegister.d4);
		var s5 = registers.AllocateR4(CPURegister.d5);
		var d3 = registers.AllocateR8(CPURegister.d3);
		var d4 = registers.AllocateR8(CPURegister.d4);
		var d5 = registers.AllocateR8(CPURegister.d5);
		Assert.Equal(0x1E252883u, EmitWord(new Node(A64.FAdd32, s3, s4, s5)));
		Assert.Equal(0x1E652883u, EmitWord(new Node(A64.FAdd64, d3, d4, d5)));
		Assert.Equal(0x1E253883u, EmitWord(new Node(A64.FSub32, s3, s4, s5)));
		Assert.Equal(0x1E653883u, EmitWord(new Node(A64.FSub64, d3, d4, d5)));
		Assert.Equal(0x1E250883u, EmitWord(new Node(A64.FMul32, s3, s4, s5)));
		Assert.Equal(0x1E650883u, EmitWord(new Node(A64.FMul64, d3, d4, d5)));
		Assert.Equal(0x1E251883u, EmitWord(new Node(A64.FDiv32, s3, s4, s5)));
		Assert.Equal(0x1E651883u, EmitWord(new Node(A64.FDiv64, d3, d4, d5)));
		Assert.Equal(0x1E204083u, EmitWord(new Node(A64.FMov32, s3, s4)));
		Assert.Equal(0x1E604083u, EmitWord(new Node(A64.FMov64, d3, d4)));
		Assert.Equal(0x1E3D2BDFu, EmitWord(new Node(A64.FAdd32, registers.AllocateR4(CPURegister.d31), registers.AllocateR4(CPURegister.d30), registers.AllocateR4(CPURegister.d29))));
		Assert.False(A64.FAdd32.IsCommutative);
		Assert.False(A64.FSub32.IsCommutative);
		Assert.False(A64.FDiv64.IsCommutative);
		Assert.True(A64.FAdd32.HasUnspecifiedSideEffect);
		Assert.True(A64.FDiv64.HasUnspecifiedSideEffect);
	}

	[Fact]
	public void BitTransfers_EncodeBothDirectionsAndWidths()
	{
		var registers = new PhysicalRegisters(false);
		var w3 = registers.Allocate32(CPURegister.R3);
		var x3 = registers.Allocate64(CPURegister.R3);
		var w4 = registers.Allocate32(CPURegister.R4);
		var x4 = registers.Allocate64(CPURegister.R4);
		var s3 = registers.AllocateR4(CPURegister.d3);
		var d3 = registers.AllocateR8(CPURegister.d3);
		var s4 = registers.AllocateR4(CPURegister.d4);
		var d4 = registers.AllocateR8(CPURegister.d4);
		Assert.Equal(0x1E260083u, EmitWord(new Node(A64.FMovToInt32, w3, s4)));
		Assert.Equal(0x9E660083u, EmitWord(new Node(A64.FMovToInt64, x3, d4)));
		Assert.Equal(0x1E270083u, EmitWord(new Node(A64.FMovFromInt32, s3, w4)));
		Assert.Equal(0x9E670083u, EmitWord(new Node(A64.FMovFromInt64, d3, x4)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.FMovToInt32, x3, s4)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.FMovFromInt64, d3, w4)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.FMovFromInt64, d3, registers.Allocate64(CPURegister.SP))));
	}

	[Fact]
	public void PrecisionConversions_EncodeAndValidateWidths()
	{
		var registers = new PhysicalRegisters(false);
		var s3 = registers.AllocateR4(CPURegister.d3);
		var s4 = registers.AllocateR4(CPURegister.d4);
		var d3 = registers.AllocateR8(CPURegister.d3);
		var d4 = registers.AllocateR8(CPURegister.d4);

		Assert.Equal(0x1E22C083u, EmitWord(new Node(A64.FCvt32To64, d3, s4)));
		Assert.Equal(0x1E624083u, EmitWord(new Node(A64.FCvt64To32, s3, d4)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.FCvt32To64, s3, s4)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.FCvt64To32, d3, d4)));
	}

	[Fact]
	public void SignedIntegerConversions_EncodeAndValidateWidths()
	{
		var registers = new PhysicalRegisters(false);
		var w4 = registers.Allocate32(CPURegister.R4);
		var x4 = registers.Allocate64(CPURegister.R4);
		var s3 = registers.AllocateR4(CPURegister.d3);
		var d3 = registers.AllocateR8(CPURegister.d3);

		Assert.Equal(0x1E220083u, EmitWord(new Node(A64.SCvtF32To32, s3, w4)));
		Assert.Equal(0x1E620083u, EmitWord(new Node(A64.SCvtF32To64, d3, w4)));
		Assert.Equal(0x9E220083u, EmitWord(new Node(A64.SCvtF64To32, s3, x4)));
		Assert.Equal(0x9E620083u, EmitWord(new Node(A64.SCvtF64To64, d3, x4)));
		Assert.Equal(0x1E230083u, EmitWord(new Node(A64.UCvtF32To32, s3, w4)));
		Assert.Equal(0x1E630083u, EmitWord(new Node(A64.UCvtF32To64, d3, w4)));
		Assert.Equal(0x9E230083u, EmitWord(new Node(A64.UCvtF64To32, s3, x4)));
		Assert.Equal(0x9E630083u, EmitWord(new Node(A64.UCvtF64To64, d3, x4)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.SCvtF64To32, d3, x4)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.UCvtF32To32, d3, w4)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.SCvtF64To64, d3, w4)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.UCvtF32To64, d3, x4)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.SCvtF32To32, d3, w4)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.SCvtF32To64, d3, x4)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.SCvtF32To64, d3, registers.Allocate32(CPURegister.SP))));
	}

	[Fact]
	public void FloatToSignedInteger_EncodesAndValidatesWidths()
	{
		var registers = new PhysicalRegisters(false);
		var w3 = registers.Allocate32(CPURegister.R3);
		var x3 = registers.Allocate64(CPURegister.R3);
		var s4 = registers.AllocateR4(CPURegister.d4);
		var d4 = registers.AllocateR8(CPURegister.d4);

		Assert.Equal(0x1E380083u, EmitWord(new Node(A64.FCvtZS32To32, w3, s4)));
		Assert.Equal(0x1E780083u, EmitWord(new Node(A64.FCvtZS64To32, w3, d4)));
		Assert.Equal(0x9E380083u, EmitWord(new Node(A64.FCvtZS32To64, x3, s4)));
		Assert.Equal(0x9E780083u, EmitWord(new Node(A64.FCvtZS64To64, x3, d4)));
		Assert.Equal(0x1E390083u, EmitWord(new Node(A64.FCvtZU32To32, w3, s4)));
		Assert.Equal(0x1E790083u, EmitWord(new Node(A64.FCvtZU64To32, w3, d4)));
		Assert.Equal(0x9E390083u, EmitWord(new Node(A64.FCvtZU32To64, x3, s4)));
		Assert.Equal(0x9E790083u, EmitWord(new Node(A64.FCvtZU64To64, x3, d4)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.FCvtZS32To32, x3, s4)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.FCvtZS64To32, w3, s4)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.FCvtZU32To64, w3, s4)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.FCvtZU64To64, x3, s4)));
	}

	[Fact]
	public void SquareRoot_EncodesAndValidatesWidths()
	{
		var registers = new PhysicalRegisters(false);
		var s3 = registers.AllocateR4(CPURegister.d3);
		var s4 = registers.AllocateR4(CPURegister.d4);
		var d3 = registers.AllocateR8(CPURegister.d3);
		var d4 = registers.AllocateR8(CPURegister.d4);

		Assert.Equal(0x1E21C083u, EmitWord(new Node(A64.FSqrt32, s3, s4)));
		Assert.Equal(0x1E61C083u, EmitWord(new Node(A64.FSqrt64, d3, d4)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.FSqrt32, d3, s4)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.FSqrt64, d3, s4)));
	}

	[Fact]
	public void RoundTowardNegativeInfinity_EncodesAndValidatesWidths()
	{
		var registers = new PhysicalRegisters(false);
		var s3 = registers.AllocateR4(CPURegister.d3);
		var s4 = registers.AllocateR4(CPURegister.d4);
		var d3 = registers.AllocateR8(CPURegister.d3);
		var d4 = registers.AllocateR8(CPURegister.d4);

		Assert.Equal(0x1E254083u, EmitWord(new Node(A64.Frintm32, s3, s4)));
		Assert.Equal(0x1E654083u, EmitWord(new Node(A64.Frintm64, d3, d4)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.Frintm32, d3, s4)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.Frintm64, d3, s4)));
	}

	[Fact]
	public void ImmediateMoves_EncodeModifiedImmediateBytes()
	{
		var registers = new PhysicalRegisters(false);
		var s3 = registers.AllocateR4(CPURegister.d3);
		var d3 = registers.AllocateR8(CPURegister.d3);
		Assert.Equal(0x1E2E1003u, EmitWord(new Node(A64.FMovImmediate32, s3, Operand.CreateConstant32(0x70))));
		Assert.Equal(0x1E701003u, EmitWord(new Node(A64.FMovImmediate64, d3, Operand.CreateConstant32(0x80))));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.FMovImmediate32, s3, Operand.CreateConstant32(256))));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.FMovImmediate32, d3, Operand.CreateConstant32(1))));
	}

	[Fact]
	public void FloatingPointSystemRegisters_EncodeReadsAndWrites()
	{
		var registers = new PhysicalRegisters(false);
		var x3 = registers.Allocate64(CPURegister.R3);
		var x4 = registers.Allocate64(CPURegister.R4);
		Assert.Equal(0xD53B4403u, EmitWord(new Node(A64.MrsFpcr, x3)));
		Assert.Equal(0xD53B4423u, EmitWord(new Node(A64.MrsFpsr, x3)));
		Assert.Equal(0xD51B4404u, EmitWord(new Node(A64.MsrFpcr) { Operand1 = x4 }));
		Assert.Equal(0xD51B4424u, EmitWord(new Node(A64.MsrFpsr) { Operand1 = x4 }));
		Assert.True(A64.MrsFpsr.HasUnspecifiedSideEffect);
		Assert.True(A64.MsrFpcr.HasUnspecifiedSideEffect);
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.MrsFpcr, registers.Allocate32(CPURegister.R3))));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.MsrFpcr) { Operand1 = registers.Allocate64(CPURegister.SP) }));
	}

	[Fact]
	public void Compare_EncodesRegisterAndZeroAndModifiesFlags()
	{
		var registers = new PhysicalRegisters(false);
		var s4 = registers.AllocateR4(CPURegister.d4);
		var s5 = registers.AllocateR4(CPURegister.d5);
		var d4 = registers.AllocateR8(CPURegister.d4);
		var d5 = registers.AllocateR8(CPURegister.d5);
		Assert.Equal(0x1E252080u, EmitWord(new Node(A64.FCmp32) { Operand1 = s4, Operand2 = s5 }));
		Assert.Equal(0x1E652080u, EmitWord(new Node(A64.FCmp64) { Operand1 = d4, Operand2 = d5 }));
		Assert.Equal(0x1E202088u, EmitWord(new Node(A64.FCmp32) { Operand1 = s4, Operand2 = Operand.Constant32_0 }));
		Assert.Equal(0x1E602088u, EmitWord(new Node(A64.FCmp64) { Operand1 = d4, Operand2 = Operand.Constant32_0 }));
		Assert.True(A64.FCmp32.IsZeroFlagModified);
		Assert.True(A64.FCmp64.IsCarryFlagModified);
		Assert.True(A64.FCmp64.IsSignFlagModified);
		Assert.True(A64.FCmp64.IsOverflowFlagModified);
		Assert.True(A64.FCmp64.HasUnspecifiedSideEffect);
	}

	[Fact]
	public void LoadsAndStores_EncodeRegisterScaledAndSignedOffsets()
	{
		var registers = new PhysicalRegisters(false);
		var s3 = registers.AllocateR4(CPURegister.d3);
		var d3 = registers.AllocateR8(CPURegister.d3);
		var x4 = registers.Allocate64(CPURegister.R4);
		var x5 = registers.Allocate64(CPURegister.R5);
		Assert.Equal(0xBC656883u, EmitWord(new Node(A64.FLdr32, s3, x4, x5)));
		Assert.Equal(0xFC656883u, EmitWord(new Node(A64.FLdr64, d3, x4, x5)));
		Assert.Equal(0xBD7FFC83u, EmitWord(new Node(A64.FLdr32, s3, x4, Operand.CreateConstant32(16380))));
		Assert.Equal(0xFD7FFC83u, EmitWord(new Node(A64.FLdr64, d3, x4, Operand.CreateConstant32(32760))));
		Assert.Equal(0xBC500083u, EmitWord(new Node(A64.FLdr32, s3, x4, Operand.CreateConstant64(-256L))));
		Assert.Equal(0xFC500083u, EmitWord(new Node(A64.FLdr64, d3, x4, Operand.CreateConstant64(-256L))));
		Assert.Equal(0xBC256883u, EmitWord(new Node(A64.FStr32) { Operand1 = x4, Operand2 = x5, Operand3 = s3 }));
		Assert.Equal(0xFC256883u, EmitWord(new Node(A64.FStr64) { Operand1 = x4, Operand2 = x5, Operand3 = d3 }));
		Assert.Equal(0xBD3FFC83u, EmitWord(new Node(A64.FStr32) { Operand1 = x4, Operand2 = Operand.CreateConstant32(16380), Operand3 = s3 }));
		Assert.Equal(0xFD3FFC83u, EmitWord(new Node(A64.FStr64) { Operand1 = x4, Operand2 = Operand.CreateConstant32(32760), Operand3 = d3 }));
		Assert.Equal(0xBC100083u, EmitWord(new Node(A64.FStr32) { Operand1 = x4, Operand2 = Operand.CreateConstant64(-256L), Operand3 = s3 }));
		Assert.Equal(0xFC100083u, EmitWord(new Node(A64.FStr64) { Operand1 = x4, Operand2 = Operand.CreateConstant64(-256L), Operand3 = d3 }));
		var sp = registers.Allocate64(CPURegister.SP);
		Assert.Equal(0xFC7E6BFFu, EmitWord(new Node(A64.FLdr64, registers.AllocateR8(CPURegister.d31), sp, registers.Allocate64(CPURegister.R30))));
		Assert.Equal(0xBD0007FFu, EmitWord(new Node(A64.FStr32) { Operand1 = sp, Operand2 = Operand.CreateConstant32(4), Operand3 = registers.AllocateR4(CPURegister.d31) }));
		Assert.True(A64.FLdr32.IsMemoryRead);
		Assert.True(A64.FStr64.IsMemoryWrite);
	}

	[Fact]
	public void InvalidRegisterKindsWidthsAndOffsetsAreRejected()
	{
		var registers = new PhysicalRegisters(false);
		var s3 = registers.AllocateR4(CPURegister.d3);
		var d4 = registers.AllocateR8(CPURegister.d4);
		var x4 = registers.Allocate64(CPURegister.R4);
		var disguised = registers.AllocateR4(CPURegister.R5);
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.FAdd32, s3, s3, d4)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.FMov32, d4, s3)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.FMov32, s3, disguised)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.FLdr32, s3, d4, Operand.Constant32_0)));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.FLdr32, s3, x4, registers.Allocate32(CPURegister.R5))));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.FLdr32, s3, x4, registers.Allocate64(CPURegister.SP))));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.FLdr32, s3, x4, Operand.CreateConstant32(16384))));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.FStr64) { Operand1 = x4, Operand2 = Operand.CreateConstant32(32768), Operand3 = d4 }));
	}

	[Theory]
	[InlineData(-256, true, true)]
	[InlineData(255, true, true)]
	[InlineData(256, true, true)]
	[InlineData(257, false, false)]
	[InlineData(16380, true, false)]
	[InlineData(32760, false, true)]
	[InlineData(32768, false, false)]
	public void AddressSelection_UsesOnlyEncodableFloatOffsets(int offset, bool immediate32, bool immediate64)
	{
		var transform = new Transform();
		var virtuals = new VirtualRegisters(false);
		SetProperty(transform, "VirtualRegisters", virtuals);
		var address = virtuals.Allocate64();
		foreach (var pair in new[] { (A64.FLdr32, virtuals.AllocateR4(), immediate32), (A64.FLdr64, virtuals.AllocateR8(), immediate64) })
		{
			var block = new BasicBlocks().CreateBlock();
			block.AfterFirst.SetInstruction(IR.Nop);
			var context = new Context(block.AfterFirst);
			Mosa.Compiler.ARM64.Transforms.BaseARM64Transform.TransformLoad(transform, context, pair.Item1, pair.Item2, address, Operand.CreateConstant32(offset));
			Assert.Equal(pair.Item3, context.Operand2.IsResolvedConstant);
			if (pair.Item3)
				Assert.Equal((long)offset, context.Operand2.ConstantSigned64);
			else
				Assert.True(context.Operand2.IsInt64 && context.Operand2.IsVirtualRegister);
		}
	}
}
