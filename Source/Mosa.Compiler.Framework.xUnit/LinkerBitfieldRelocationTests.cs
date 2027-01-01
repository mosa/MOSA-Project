// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework.Linker;
using Mosa.Utility.Configuration;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public class LinkerBitfieldRelocationTests
{
	private static MosaLinker CreateLinker(ulong baseAddress = 0x123456789ABC0000)
	{
		var compiler = (Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Compiler));
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.BaseAddress = baseAddress;
		SetCompilerProperty(compiler, "MosaSettings", settings);
		SetCompilerProperty(compiler, "Architecture", new Mosa.Compiler.x64.Architecture());
		SetCompilerProperty(compiler, "LockMonitor", new LockMonitor(compiler));
		return new MosaLinker(compiler);
	}

	private static void SetCompilerProperty(Compiler compiler, string name, object value)
	{
		typeof(Compiler).GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(compiler, value);
	}

	private static (MosaLinker Linker, LinkerSymbol Code, Operand Symbol, OpcodeEncoder Encoder) CreateEncoder(ulong baseAddress = 0x123456789ABC0000)
	{
		var linker = CreateLinker(baseAddress);
		var target = linker.DefineSymbol("target", SectionKind.Text, 1, 4);
		linker.SetFirst(target);
		var code = linker.DefineSymbol("code", SectionKind.Text, 1, 0);
		var encoder = new OpcodeEncoder(32);
		_ = new CodeEmitter("code", linker, code.Stream, encoder);
		return (linker, code, Operand.CreateLabel("target", false), encoder);
	}

	private static uint Word(LinkerSymbol symbol) => BitConverter.ToUInt32(((MemoryStream)symbol.Stream).ToArray());

	[Theory]
	[InlineData(0, 0L, 0L)]
	[InlineData(12, 0x123L, 0x456L)]
	[InlineData(16, -100L, -23L)]
	[InlineData(32, 0x123456L, -0x567L)]
	[InlineData(48, -1L, 0L)]
	public void ARM64WordRelocation_PatchesShiftedFieldWithBothAddends(int shift, long operandOffset, long instructionOffset)
	{
		var (linker, code, symbol, encoder) = CreateEncoder();
		symbol.Offset = operandOffset;
		encoder.Append8Bits(0xD2);
		encoder.Append3Bits(5);
		encoder.AppendNBitImmediate(symbol, 16, (byte)shift, instructionOffset);
		encoder.Append5Bits(19);
		Assert.Equal(0xD2A00013u, Word(code));
		linker.FinalizeLayout();
		var value = unchecked(0x123456789ABC0000UL + (ulong)operandOffset + (ulong)instructionOffset);
		Assert.Equal(0xD2A00013u | (uint)(((value >> shift) & 0xFFFF) << 5), Word(code));
	}

	[Fact]
	public void ARM32SplitImmediate_TwoRelocationsPreserveEachOtherAndOpcode()
	{
		var (linker, code, symbol, encoder) = CreateEncoder(0x12340000);
		symbol.Offset = 0xABCD;
		encoder.Append12Bits(0xE30);
		encoder.Append4BitImmediate(symbol, 12);
		encoder.Append4Bits(7);
		encoder.Append12BitImmediate(symbol);
		Assert.Equal(2, code.LinkRequests.Count);
		Assert.Equal(0xE3007000u, Word(code));
		linker.FinalizeLayout();
		Assert.Equal(0xE30A7BCDu, Word(code));
	}

	[Fact]
	public void MissingReference_ThrowsInsteadOfPatching()
	{
		var (linker, code, symbol, encoder) = CreateEncoder();
		var missing = Operand.CreateLabel("missing", false);
		encoder.Append16Bits(0xABCD);
		encoder.Append16BitImmediate(missing);
		Assert.Throws<CompilerException>(() => linker.FinalizeLayout());
		Assert.Equal(0xABCD0000u, Word(code));
	}

	[Theory]
	[InlineData(0, 1, 0)]
	[InlineData(31, 1, 31)]
	[InlineData(0, 32, 0)]
	public void WordBitfield_BoundariesPreserveOtherBits(byte bitOffset, byte size, int expectedShift)
	{
		var linker = CreateLinker();
		var code = linker.DefineSymbol("code", SectionKind.Text, 1, 4, new byte[] { 0xAA, 0xAA, 0xAA, 0xAA });
		var target = linker.DefineSymbol("target", SectionKind.Text, 1, 4);
		linker.SetFirst(target);
		linker.Link(LinkType.AbsoluteAddress, code, 0, target, 1, bitOffset, size, 0, 32);
		linker.FinalizeLayout();
		var mask = size == 32 ? 0xFFFFFFFFu : 1u << expectedShift;
		var expected = (0xAAAAAAAAu & ~mask) | ((uint)(target.VirtualAddress + 1) << expectedShift & mask);
		Assert.Equal(expected, Word(code));
	}

	[Fact]
	public void RelativePatch_NegativeDisplacementUsesTwosComplement()
	{
		var linker = CreateLinker(0x1000);
		var target = linker.DefineSymbol("target", SectionKind.Text, 1, 4);
		var code = linker.DefineSymbol("code", SectionKind.Text, 1, 4, new byte[] { 0x00, 0x00, 0x00, 0x14 });
		linker.SetFirst(target);
		linker.Link(LinkType.RelativeOffset, code, 0, target, -4, 0, 26, 2, 32);
		linker.FinalizeLayout();
		Assert.Equal(0x17FFFFFEu, Word(code));
	}

	[Fact]
	public void InvalidRelocationFields_AreRejected()
	{
		var linker = CreateLinker();
		var code = linker.DefineSymbol("code", SectionKind.Text, 1, 4);
		Assert.Throws<ArgumentOutOfRangeException>(() => code.ApplyPatch(0, 1, 0, 0, 0, 32));
		Assert.Throws<ArgumentOutOfRangeException>(() => code.ApplyPatch(0, 1, 31, 2, 0, 32));
		Assert.Throws<ArgumentOutOfRangeException>(() => code.ApplyPatch(0, 1, 0, 1, 64, 32));
		Assert.Throws<ArgumentOutOfRangeException>(() => code.ApplyPatch(0, 1, 0, 12, 0, 0));
	}

	[Fact]
	public void WordImmediate_RejectsOverflowForResolvedAndUnresolvedOperands()
	{
		var (_, _, symbol, encoder) = CreateEncoder();
		encoder.Append24Bits(0x123456);
		Assert.Throws<ArgumentOutOfRangeException>(() => encoder.AppendNBitImmediate(symbol, 9, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => encoder.AppendNBitImmediate(Operand.CreateConstant(1), 9, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => encoder.AppendNBitImmediate(symbol, 8, 64));
	}

	[Fact]
	public void ARM32LocalBranches_ResolveForwardAndBackwardAtInstructionStart()
	{
		var linker = CreateLinker();
		var code = linker.DefineSymbol("code", SectionKind.Text, 1, 0);
		var encoder = new OpcodeEncoder(32);
		var emitter = new CodeEmitter("code", linker, code.Stream, encoder);
		emitter.Label(1);
		encoder.Append8Bits(0xEA);
		encoder.EmitRelative24x4(2);
		encoder.Append32Bits(0xE1A00000);
		encoder.Append8Bits(0x1A);
		encoder.EmitRelative24x4(1);
		emitter.Label(2);
		emitter.ResolvePatches(null);
		var bytes = ((MemoryStream)code.Stream).ToArray();
		Assert.Equal(0xEA000001u, BitConverter.ToUInt32(bytes, 0));
		Assert.Equal(0xE1A00000u, BitConverter.ToUInt32(bytes, 4));
		Assert.Equal(0x1AFFFFFCu, BitConverter.ToUInt32(bytes, 8));
	}

	[Fact]
	public void ARM64LocalBranches_ResolveForwardAndBackwardAtInstructionStart()
	{
		var linker = CreateLinker();
		var code = linker.DefineSymbol("code", SectionKind.Text, 1, 0);
		var encoder = new OpcodeEncoder(32);
		var emitter = new CodeEmitter("code", linker, code.Stream, encoder);
		emitter.Label(1);
		encoder.Append4Bits(0b0001);
		encoder.Append2Bits(0b01);
		encoder.EmitRelative26x4(2);
		encoder.Append32Bits(0xD503201F);
		encoder.Append4Bits(0b0101);
		encoder.Append4Bits(0b0100);
		encoder.EmitRelative19x4(1);
		encoder.Append1Bit(0);
		encoder.Append4Bits(0);
		emitter.Label(2);
		emitter.ResolvePatches(null);
		var bytes = ((MemoryStream)code.Stream).ToArray();
		Assert.Equal(0x14000003u, BitConverter.ToUInt32(bytes, 0));
		Assert.Equal(0xD503201Fu, BitConverter.ToUInt32(bytes, 4));
		Assert.Equal(0x54FFFFC0u, BitConverter.ToUInt32(bytes, 8));
	}

	[Theory]
	[InlineData(-33554432, true)]
	[InlineData(33554428, true)]
	[InlineData(-33554436, false)]
	[InlineData(33554432, false)]
	[InlineData(2, false)]
	public void ARM32LocalBranch_ValidatesDisplacement(int displacement, bool valid)
	{
		var linker = CreateLinker();
		var code = linker.DefineSymbol("code", SectionKind.Text, 1, 0);
		var encoder = new OpcodeEncoder(32);
		var emitter = new CodeEmitter("code", linker, code.Stream, encoder);
		encoder.Append8Bits(0xEA);
		encoder.EmitRelative24x4(1);
		emitter.Labels.Add(1, displacement + 8);
		if (valid)
		{
			emitter.ResolvePatches(null);
			Assert.Equal(0xEA000000u | ((uint)(displacement >> 2) & 0xFFFFFFu), Word(code));
		}
		else
		{
			Assert.Throws<ArgumentOutOfRangeException>(() => emitter.ResolvePatches(null));
			Assert.Equal(0xEA000000u, Word(code));
		}
	}

	[Theory]
	[InlineData(-33554432, true)]
	[InlineData(33554428, true)]
	[InlineData(-33554436, false)]
	[InlineData(33554432, false)]
	[InlineData(2, false)]
	public void ARM32LinkedBl_UsesSymbolAddendAndValidatesDisplacement(int displacement, bool valid)
	{
		var (linker, code, symbol, encoder) = CreateEncoder(0x1000);
		symbol.Offset = displacement + 12;
		encoder.Append8Bits(0xEB);
		encoder.EmitRelative24x4(symbol);
		if (valid)
		{
			linker.FinalizeLayout();
			Assert.Equal(0xEB000000u | ((uint)(displacement >> 2) & 0xFFFFFFu), Word(code));
		}
		else
		{
			Assert.Throws<CompilerException>(() => linker.FinalizeLayout());
			Assert.Equal(0xEB000000u, Word(code));
		}
	}

	[Fact]
	public void Integer64ResolvedConstant_EmitsAllBits()
	{
		var linker = CreateLinker();
		var code = linker.DefineSymbol("code", SectionKind.Text, 1, 0);
		var encoder = new OpcodeEncoder(8);
		_ = new CodeEmitter("code", linker, code.Stream, encoder);
		encoder.AppendInteger64(Operand.CreateConstant(0x123456789ABCDEFL));
		Assert.Equal(0x123456789ABCDEFul, BitConverter.ToUInt64(((MemoryStream)code.Stream).ToArray()));
	}

	[Fact]
	public void IntegerRelocations_IncludeSymbolAndFullWidthOffset()
	{
		var linker = CreateLinker(0x1000);
		var target = linker.DefineSymbol("target", SectionKind.Text, 1, 4);
		linker.SetFirst(target);
		var code = linker.DefineSymbol("code", SectionKind.Text, 1, 0);
		var encoder = new OpcodeEncoder(8);
		_ = new CodeEmitter("code", linker, code.Stream, encoder);
		var symbol = Operand.CreateLabel("target", false);
		symbol.Offset = -0x120;
		encoder.AppendInteger32WithOffset(symbol, Operand.CreateConstant(0x234));
		encoder.AppendInteger64WithOffset(symbol, Operand.CreateConstant(0x100000234L));
		linker.FinalizeLayout();
		var bytes = ((MemoryStream)code.Stream).ToArray();
		Assert.Equal(0x1114u, BitConverter.ToUInt32(bytes, 0));
		Assert.Equal(0x100001114ul, BitConverter.ToUInt64(bytes, 4));
	}

	[Fact]
	public void ARM32LinkedBl_RejectsNonSymbolAndNamelessTargets()
	{
		var (_, code, _, encoder) = CreateEncoder();
		encoder.Append8Bits(0xEB);
		Assert.Throws<ArgumentException>(() => encoder.EmitRelative24x4(Operand.CreateConstant(123)));
		Assert.Throws<ArgumentException>(() => encoder.EmitRelative24x4(Operand.CreateLabel((string)null, true)));
		Assert.Throws<ArgumentException>(() => encoder.EmitRelative24x4(null));
		Assert.Empty(code.LinkRequests);
	}

	[Theory]
	[InlineData(long.MinValue)]
	[InlineData(long.MaxValue)]
	public void ARM32LinkedBl_RejectsExtremeSymbolAddendsWithoutWrapping(long addend)
	{
		var (linker, code, symbol, encoder) = CreateEncoder(0x1000);
		symbol.Offset = addend;
		encoder.Append8Bits(0xEB);
		encoder.EmitRelative24x4(symbol);
		Assert.Throws<CompilerException>(() => linker.FinalizeLayout());
		Assert.Equal(0xEB000000u, Word(code));
	}

	[Theory]
	[InlineData(-134217728, true)]
	[InlineData(134217724, true)]
	[InlineData(-134217732, false)]
	[InlineData(134217728, false)]
	[InlineData(2, false)]
	public void ARM64LinkedBl_UsesInstructionPcAndValidatesDisplacement(int displacement, bool valid)
	{
		var (linker, code, symbol, encoder) = CreateEncoder(0x1000);
		symbol.Offset = displacement + 4;
		encoder.Append4Bits(0b1001);
		encoder.Append2Bits(0b01);
		encoder.EmitRelative26x4(symbol);
		if (valid)
		{
			linker.FinalizeLayout();
			Assert.Equal(0x94000000u | ((uint)(displacement >> 2) & 0x03FFFFFFu), Word(code));
		}
		else
		{
			Assert.Throws<CompilerException>(() => linker.FinalizeLayout());
			Assert.Equal(0x94000000u, Word(code));
		}
	}

	[Fact]
	public void ARM64LinkedBl_RejectsInvalidTargetsAndExtremeAddends()
	{
		var (linker, code, symbol, encoder) = CreateEncoder(0x1000);
		encoder.Append4Bits(0b1001);
		encoder.Append2Bits(0b01);
		Assert.Throws<ArgumentException>(() => encoder.EmitRelative26x4(Operand.CreateConstant(123)));
		Assert.Throws<ArgumentException>(() => encoder.EmitRelative26x4(Operand.CreateLabel((string)null, false)));
		Assert.Throws<ArgumentException>(() => encoder.EmitRelative26x4(null));
		Assert.Empty(code.LinkRequests);
		var (_, _, _, misalignedEncoder) = CreateEncoder(0x1000);
		Assert.Throws<InvalidOperationException>(() => misalignedEncoder.EmitRelative26x4(symbol));

		var (extremeLinker, extremeCode, extremeSymbol, extremeEncoder) = CreateEncoder(0x1000);
		extremeSymbol.Offset = long.MaxValue;
		extremeEncoder.Append4Bits(0b1001);
		extremeEncoder.Append2Bits(0b01);
		extremeEncoder.EmitRelative26x4(extremeSymbol);
		Assert.Throws<CompilerException>(() => extremeLinker.FinalizeLayout());
		Assert.Equal(0x94000000u, Word(extremeCode));
	}
}
