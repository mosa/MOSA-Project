// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Linker;
using Mosa.Utility.Configuration;
using Xunit;
using RV = Mosa.Compiler.RISCV64.RISCV64;
using Register = Mosa.Compiler.RISCV64.CPURegister;

namespace Mosa.Compiler.RISCV64.xUnit;

public sealed class InstructionEncodingTests
{
	private static MosaLinker CreateLinker(ulong baseAddress = 0x1000)
	{
		var compiler = (Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Framework.Compiler));
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.BaseAddress = baseAddress;
		settings.LinkerFormat = "elf64";
		SetProperty(compiler, "MosaSettings", settings);
		SetProperty(compiler, "Architecture", new Architecture());
		SetProperty(compiler, "LockMonitor", new LockMonitor(compiler));
		return new MosaLinker(compiler);
	}

	private static void SetProperty(object instance, string name, object value)
	{
		instance.GetType().GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
	}

	private static (MosaLinker Linker, LinkerSymbol Code, CodeEmitter Emitter, OpcodeEncoder Encoder) CreateEncoder(ulong baseAddress = 0x1000)
	{
		var linker = CreateLinker(baseAddress);
		var code = linker.DefineSymbol("code", SectionKind.Text, 4, 0);
		var encoder = new OpcodeEncoder(32);
		var emitter = new CodeEmitter("code", linker, code.Stream, encoder);
		return (linker, code, emitter, encoder);
	}

	private static uint EmitWord(Node node)
	{
		var (_, code, _, encoder) = CreateEncoder();
		node.Instruction.Emit(node, encoder);
		return BitConverter.ToUInt32(((MemoryStream)code.Stream).ToArray());
	}

	private static Operand Reg(PhysicalRegister register) => new PhysicalRegisters(false).Allocate64(register);

	private static void SetVirtualAddress(LinkerSymbol symbol, ulong address)
	{
		typeof(LinkerSymbol).GetProperty(nameof(LinkerSymbol.VirtualAddress)).SetValue(symbol, address);
	}

	[Fact]
	public void IntegerAndMemoryInstructions_EncodeExpectedWords()
	{
		var registers = new PhysicalRegisters(false);
		var t0 = registers.Allocate64(Register.T0);
		var t1 = registers.Allocate64(Register.T1);
		var t2 = registers.Allocate64(Register.T2);

		Assert.Equal(0xFFF30293u, EmitWord(new Node(RV.Addi, t0, t1, Operand.CreateConstant64(-1))));
		Assert.Equal(0x007302B3u, EmitWord(new Node(RV.Add, t0, t1, t2)));
		Assert.Equal(0x40735293u, EmitWord(new Node(RV.Srai, t0, t1, Operand.CreateConstant64(7))));
		Assert.Equal(0xFF833283u, EmitWord(new Node(RV.Ld, t0, t1, Operand.CreateConstant64(-8))));
		var store = new Node(RV.Sw, 3, 0) { Operand1 = t1, Operand2 = Operand.CreateConstant64(16), Operand3 = t2 };
		Assert.Equal(0x00732823u, EmitWord(store));
		Assert.Equal(0x027312B3u, EmitWord(new Node(RV.Mulh, t0, t1, t2)));
		Assert.Equal(0x000000E7u, EmitWord(new Node(RV.CallRegister, 1, 0) { Operand1 = Reg(Register.Zero) }));
		Assert.Equal(0x000300E7u, EmitWord(new Node(RV.CallRegister, 1, 0) { Operand1 = t1 }));
		Assert.Equal(0x000600E7u, EmitWord(new Node(RV.CallRegister, 1, 0) { Operand1 = Reg(Register.A2) }));
		Assert.Equal(0x00008067u, EmitWord(new Node(RV.Ret)));
		Assert.Equal(0x00000073u, EmitWord(new Node(RV.Ecall)));
		var address = registers.Allocate64(Register.A1);
		var oldValue = registers.Allocate64(Register.A0);
		var status = registers.Allocate64(Register.A2);
		var newValue = registers.Allocate64(Register.A3);
		var zero = registers.Allocate64(Register.Zero);
		Assert.Equal(0x1005A52Fu, EmitWord(new Node(RV.LrW, oldValue, address, zero)));
		Assert.Equal(0x18D5A62Fu, EmitWord(new Node(RV.ScW, status, address, newValue)));
		Assert.Equal(0x1005B52Fu, EmitWord(new Node(RV.LrD, oldValue, address, zero)));
		Assert.Equal(0x18D5B62Fu, EmitWord(new Node(RV.ScD, status, address, newValue)));
		Assert.Equal(0x0330000Fu, EmitWord(new Node(RV.Fence)));
	}

	[Fact]	public void DeviceMemoryInstructions_AreSideEffectingAndEncodeExpectedWords()
	{
		var registers = new PhysicalRegisters(false);
		var result = registers.Allocate64(Register.A0);
		var address = registers.Allocate64(Register.A1);
		var value = registers.Allocate64(Register.A2);

		Assert.Equal(0x0005C503u, EmitWord(new Node(RV.MmioLoad8, result, address, Operand.Constant64_0)));
		Assert.Equal(0x0005D503u, EmitWord(new Node(RV.MmioLoad16, result, address, Operand.Constant64_0)));
		Assert.Equal(0x0005E503u, EmitWord(new Node(RV.MmioLoad32, result, address, Operand.Constant64_0)));
		Assert.Equal(0x00C58023u, EmitWord(new Node(RV.MmioStore8, 3, 0) { Operand1 = address, Operand2 = Operand.Constant64_0, Operand3 = value }));
		Assert.Equal(0x00C59023u, EmitWord(new Node(RV.MmioStore16, 3, 0) { Operand1 = address, Operand2 = Operand.Constant64_0, Operand3 = value }));
		Assert.Equal(0x00C5A023u, EmitWord(new Node(RV.MmioStore32, 3, 0) { Operand1 = address, Operand2 = Operand.Constant64_0, Operand3 = value }));
		Assert.Equal(0x0FF0000Fu, EmitWord(new Node(RV.DeviceFence)));
		Assert.True(RV.MmioLoad8.IsMemoryRead && RV.MmioLoad8.HasUnspecifiedSideEffect);
		Assert.True(RV.MmioLoad16.IsMemoryRead && RV.MmioLoad16.HasUnspecifiedSideEffect);
		Assert.True(RV.MmioLoad32.IsMemoryRead && RV.MmioLoad32.HasUnspecifiedSideEffect);
		Assert.True(RV.MmioStore8.IsMemoryWrite && RV.MmioStore8.HasUnspecifiedSideEffect);
		Assert.True(RV.MmioStore16.IsMemoryWrite && RV.MmioStore16.HasUnspecifiedSideEffect);
		Assert.True(RV.MmioStore32.IsMemoryWrite && RV.MmioStore32.HasUnspecifiedSideEffect);
		Assert.True(RV.DeviceFence.HasUnspecifiedSideEffect);
	}

	[Fact]	public void FloatingPointInstructions_EncodeExpectedWords()
	{
		var registers = new PhysicalRegisters(false);
		var address = registers.Allocate64(Register.A0);
		var f0 = registers.AllocateR4(Register.F0);
		var f1 = registers.AllocateR8(Register.F1);
		var f2 = registers.AllocateR4(Register.F2);
		var f3 = registers.AllocateR8(Register.F3);
		Assert.Equal(0x00052007u, EmitWord(new Node(RV.Flw, f0, address, Operand.Constant64_0)));
		Assert.Equal(0x00853087u, EmitWord(new Node(RV.Fld, f1, address, Operand.CreateConstant64(8))));
		Assert.Equal(0x00252827u, EmitWord(new Node(RV.Fsw, 3, 0) { Operand1 = address, Operand2 = Operand.CreateConstant64(16), Operand3 = f2 }));
		Assert.Equal(0x00353C27u, EmitWord(new Node(RV.Fsd, 3, 0) { Operand1 = address, Operand2 = Operand.CreateConstant64(24), Operand3 = f3 }));

		var a0 = registers.Allocate64(Register.A0);
		var a1 = registers.Allocate64(Register.A1);
		var a2 = registers.Allocate64(Register.A2);
		var a3 = registers.Allocate64(Register.A3);
		var f4 = registers.AllocateR4(Register.F4);
		var f5 = registers.AllocateR4(Register.F5);
		var f6 = registers.AllocateR8(Register.F6);
		var f7 = registers.AllocateR8(Register.F7);
		var zero = registers.Allocate64(Register.Zero);
		Assert.Equal(0xE0020553u, EmitWord(new Node(RV.FmvXW, a0, f4, zero)));
		Assert.Equal(0xF00582D3u, EmitWord(new Node(RV.FmvWX, f5, a1, zero)));
		Assert.Equal(0xE2030653u, EmitWord(new Node(RV.FmvXD, a2, f6, zero)));
		Assert.Equal(0xF20683D3u, EmitWord(new Node(RV.FmvDX, f7, a3, zero)));

		var f8 = registers.AllocateR4(Register.F28);
		var f9 = registers.AllocateR4(Register.F29);
		var f10 = registers.AllocateR4(Register.F10);
		Assert.Equal(28u, f8.Register.RegisterCode);
		Assert.Equal(29u, f9.Register.RegisterCode);
		Assert.Equal(10u, f10.Register.RegisterCode);
		Assert.Equal(0x00AEFE53u, EmitWord(new Node(RV.FaddS, f8, f9, f10)));
		var f11 = registers.AllocateR8(Register.F11);
		var f12 = registers.AllocateR8(Register.F12);
		var f13 = registers.AllocateR8(Register.F13);
		Assert.Equal(0x02D675D3u, EmitWord(new Node(RV.FaddD, f11, f12, f13)));
		Assert.Equal(0x580EFE53u, EmitWord(new Node(RV.FsqrtS, f8, f9, zero)));
		Assert.Equal(0x5A0675D3u, EmitWord(new Node(RV.FsqrtD, f11, f12, zero)));

		var integer = registers.Allocate64(Register.A0);
		var single = registers.AllocateR4(Register.F1);
		var doublePrecision = registers.AllocateR8(Register.F1);
		Assert.Equal(0xD20500D3u, EmitWord(new Node(RV.FcvtDW, doublePrecision, integer)));
		Assert.Equal(0xD21500D3u, EmitWord(new Node(RV.FcvtDWu, doublePrecision, integer)));
		Assert.Equal(0xD22500D3u, EmitWord(new Node(RV.FcvtDL, doublePrecision, integer)));
		Assert.Equal(0xD23500D3u, EmitWord(new Node(RV.FcvtDLu, doublePrecision, integer)));
		Assert.Equal(0xD00500D3u, EmitWord(new Node(RV.FcvtSW, single, integer)));
		Assert.Equal(0xD01500D3u, EmitWord(new Node(RV.FcvtSWu, single, integer)));
		Assert.Equal(0xD02500D3u, EmitWord(new Node(RV.FcvtSL, single, integer)));
		Assert.Equal(0xD03500D3u, EmitWord(new Node(RV.FcvtSLu, single, integer)));
		Assert.Equal(0xC2009553u, EmitWord(new Node(RV.FcvtWD, integer, doublePrecision)));
		Assert.Equal(0xC2109553u, EmitWord(new Node(RV.FcvtWUD, integer, doublePrecision)));
		Assert.Equal(0xC2209553u, EmitWord(new Node(RV.FcvtLD, integer, doublePrecision)));
		Assert.Equal(0xC2309553u, EmitWord(new Node(RV.FcvtLUD, integer, doublePrecision)));
		Assert.Equal(0xC0009553u, EmitWord(new Node(RV.FcvtWS, integer, single)));
		Assert.Equal(0xC0109553u, EmitWord(new Node(RV.FcvtWUS, integer, single)));
		Assert.Equal(0xC0209553u, EmitWord(new Node(RV.FcvtLS, integer, single)));
		Assert.Equal(0xC0309553u, EmitWord(new Node(RV.FcvtLUS, integer, single)));
		Assert.Equal(0x420080D3u, EmitWord(new Node(RV.FcvtDS, doublePrecision, single)));
		Assert.Equal(0x401080D3u, EmitWord(new Node(RV.FcvtSD, single, doublePrecision)));

		var left = registers.AllocateR8(Register.F1);
		var right = registers.AllocateR8(Register.F2);
		Assert.Equal(0xA220A553u, EmitWord(new Node(RV.FeqD, integer, left, right)));
		Assert.Equal(0xA2209553u, EmitWord(new Node(RV.FltD, integer, left, right)));
		Assert.Equal(0xA2208553u, EmitWord(new Node(RV.FleD, integer, left, right)));
		left = registers.AllocateR4(Register.F1);
		right = registers.AllocateR4(Register.F2);
		Assert.Equal(0xA020A553u, EmitWord(new Node(RV.FeqS, integer, left, right)));
		Assert.Equal(0xA0209553u, EmitWord(new Node(RV.FltS, integer, left, right)));
		Assert.Equal(0xA0208553u, EmitWord(new Node(RV.FleS, integer, left, right)));
	}

	[Fact]
	public void NegativeInt32Constants_UseSignedImmediateEncoding()
	{
		var registers = new PhysicalRegisters(false);
		var result = registers.Allocate64(Register.T0);
		var source = registers.Allocate64(Register.T1);
		var value = registers.Allocate64(Register.T2);
		var immediate = Operand.CreateConstant32(-8);
		Assert.Equal(0xFF830293u, EmitWord(new Node(RV.Addi, result, source, immediate)));
		var store = new Node(RV.Sd, 3, 0) { Operand1 = source, Operand2 = immediate, Operand3 = value };
		Assert.Equal(0xFE733C23u, EmitWord(store));
		var zeroStore = new Node(RV.Sd, 3, 0) { Operand1 = source, Operand2 = immediate, Operand3 = Operand.Constant64_0 };
		Assert.Equal(0xFE033C23u, EmitWord(zeroStore));
	}

	[Fact]
	public void ImmediateBoundaries_AreEnforced()
	{
		var registers = new PhysicalRegisters(false);
		var result = registers.Allocate64(Register.T0);
		var source = registers.Allocate64(Register.T1);

		Assert.Equal(0x7FF30293u, EmitWord(new Node(RV.Addi, result, source, Operand.CreateConstant64(2047))));
		Assert.Equal(0x80030293u, EmitWord(new Node(RV.Addi, result, source, Operand.CreateConstant64(-2048))));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(RV.Addi, result, source, Operand.CreateConstant64(2048))));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(RV.Addi, result, source, Operand.CreateConstant64(-2049))));
	}

	[Fact]
	public void LocalBranchAndJump_PatchForwardAndBackwardDisplacements()
	{
		var (_, code, emitter, encoder) = CreateEncoder();
		var registers = new PhysicalRegisters(false);
		var left = registers.Allocate64(Register.T0);
		var right = registers.Allocate64(Register.T1);
		var blocks = new BasicBlocks();
		var backward = blocks.CreateBlock();
		var forward = blocks.CreateBlock();
		var block = blocks.CreateBlock();

		emitter.Label(backward.Label);
		var context = new Context(block.AfterFirst);
		context.SetInstruction(RV.Bne, null, left, right, null);
		context.AddBranchTarget(forward);
		context.Instruction.Emit(context.Node, encoder);
		encoder.Append32Bits(0x00000013);
		var jump = new Node(RV.J, backward);
		jump.Instruction.Emit(jump, encoder);
		emitter.Label(forward.Label);
		emitter.ResolvePatches(null);

		var bytes = ((MemoryStream)code.Stream).ToArray();
		Assert.Equal(0x00629663u, BitConverter.ToUInt32(bytes, 0));
		Assert.Equal(0x00000013u, BitConverter.ToUInt32(bytes, 4));
		Assert.Equal(0xFF9FF06Fu, BitConverter.ToUInt32(bytes, 8));
	}

	[Theory]
	[InlineData(-4096, true)]
	[InlineData(4092, true)]
	[InlineData(-4100, false)]
	[InlineData(4096, false)]
	[InlineData(2, false)]
	public void LinkedBranch_ValidatesDisplacement(int displacement, bool valid)
	{
		var (linker, code, _, encoder) = CreateEncoder();
		var target = linker.DefineSymbol("target", SectionKind.Text, 2, 2);
		linker.SetFirst(code);
		var symbol = Operand.CreateLabel("target", false);
		symbol.Offset = displacement - 4;
		var registers = new PhysicalRegisters(false);
		var branch = new Node(RV.Beq, 3, 0)
		{
			Operand1 = registers.Allocate64(Register.T0),
			Operand2 = registers.Allocate64(Register.T1),
			Operand3 = symbol,
		};
		branch.Instruction.Emit(branch, encoder);

		if (valid)
		{
			linker.FinalizeLayout();
			Assert.Equal(0x1004ul, target.VirtualAddress);
		}
		else
		{
			Assert.Throws<CompilerException>(() => linker.FinalizeLayout());
		}
	}

	[Fact]
	public void FixedCall_PatchesBothInstructionsAndPreservesAddend()
	{
		var (linker, code, _, encoder) = CreateEncoder(0x1000);
		var target = linker.DefineSymbol("target", SectionKind.Text, 4, 4);
		linker.SetFirst(code);
		var symbol = Operand.CreateLabel("target", false);
		symbol.Offset = 0x123;
		var call = new Node(RV.Call, 1, 0)
		{
			Operand1 = symbol,
		};
		call.Instruction.Emit(call, encoder);
		Assert.Equal(0x00000097u, BitConverter.ToUInt32(((MemoryStream)code.Stream).ToArray(), 0));
		Assert.Equal(0x000080E7u, BitConverter.ToUInt32(((MemoryStream)code.Stream).ToArray(), 4));

		linker.FinalizeLayout();
		var bytes = ((MemoryStream)code.Stream).ToArray();
		var displacement = (long)target.VirtualAddress + 0x123 - (long)code.VirtualAddress;
		var upper = (displacement + 0x800) >> 12;
		var lower = displacement - (upper << 12);
		Assert.Equal(0x00000097u | ((uint)upper << 12), BitConverter.ToUInt32(bytes, 0));
		Assert.Equal(0x000080E7u | ((uint)lower << 20), BitConverter.ToUInt32(bytes, 4));
		var request = Assert.Single(code.LinkRequests);
		Assert.Equal(LinkType.RISCV64Call, request.LinkType);
		Assert.Equal(0x123, request.ReferenceOffset);
	}

	[Fact]
	public void PairedAddressMaterialization_PatchesHighAndLowWithLinkedRelocations()
	{
		var (linker, code, _, encoder) = CreateEncoder(0x1000);
		var target = linker.DefineSymbol("target", SectionKind.Text, 4, 4);
		linker.SetFirst(code);
		var symbol = Operand.CreateLabel("target", false);
		symbol.Offset = 0x123;
		encoder.EmitRISCVAddress(symbol, 0x00000517, 0x00050513);
		Assert.Equal(2, code.LinkRequests.Count);
		Assert.Equal(LinkType.RISCV64PCRelHi20, code.LinkRequests[0].LinkType);
		Assert.Equal(LinkType.RISCV64PCRelLo12I, code.LinkRequests[1].LinkType);
		Assert.Same(code, code.LinkRequests[1].ReferenceSymbol);
		Assert.Equal(code.LinkRequests[0].PatchOffset, code.LinkRequests[1].ReferenceOffset);

		linker.FinalizeLayout();
		var displacement = (long)target.VirtualAddress + 0x123 - (long)code.VirtualAddress;
		var upper = (displacement + 0x800) >> 12;
		var lower = displacement - (upper << 12);
		var bytes = ((MemoryStream)code.Stream).ToArray();
		Assert.Equal(0x00000517u | ((uint)upper & 0xFFFFF) << 12, BitConverter.ToUInt32(bytes, 0));
		Assert.Equal(0x00050513u | ((uint)lower & 0xFFF) << 20, BitConverter.ToUInt32(bytes, 4));
	}

	[Theory]
	[InlineData(0x7FF, 0, 0x7FF)]
	[InlineData(0x800, 1, -0x800)]
	[InlineData(0xFFF, 1, -1)]
	[InlineData(-0x801, -1, 0x7FF)]
	[InlineData(-0x800, 0, -0x800)]
	public void PairedAddressMaterialization_RoundsHighAndLowTogether(long displacement, long expectedUpper, long expectedLower)
	{
		var (linker, code, _, encoder) = CreateEncoder(0x1000);
		var target = linker.DefineSymbol("target", SectionKind.Text, 4, 4, new byte[4]);
		SetVirtualAddress(code, 0x1000);
		SetVirtualAddress(target, (ulong)(0x1000 + displacement));
		linker.SetFirst(code);
		encoder.EmitRISCVAddress(Operand.CreateLabel("target", false), 0x00000517, 0x00050513);

		linker.FinalizeLayout();
		Assert.Equal((ulong)(0x1000 + displacement), target.VirtualAddress);

		var bytes = ((MemoryStream)code.Stream).ToArray();
		Assert.Equal(0x00000517u | ((uint)expectedUpper & 0xFFFFF) << 12, BitConverter.ToUInt32(bytes, 0));
		Assert.Equal(0x00050513u | ((uint)expectedLower & 0xFFF) << 20, BitConverter.ToUInt32(bytes, 4));
	}

	[Fact]
	public void LowerImmediate_WithoutHighPart_Throws()
	{
		var (linker, code, _, encoder) = CreateEncoder();
		var target = linker.DefineSymbol("target", SectionKind.Text, 4, 4);
		SetVirtualAddress(code, 0x1000);
		SetVirtualAddress(target, 0x2000);
		linker.SetFirst(code);
		encoder.EmitRISCVLowerImmediate(code, 0, 0x00050513);

		var exception = Assert.Throws<Mosa.Compiler.Common.Exceptions.CompilerException>(() => linker.FinalizeLayout());
		Assert.Contains("Missing RISC-V HI20", exception.Message);
	}

	[Fact]
	public void LoadAddress_LocalTarget_UsesRoundedLocalPatches()
	{
		var (linker, code, emitter, encoder) = CreateEncoder(0x1000);
		var blocks = new BasicBlocks();
		var target = blocks.CreateBlock();
		var result = Reg(Register.A2);
		var node = new Node(RV.LoadAddress, 1, 1) { Result = result };
		node.AddBranchTarget(target);
		node.Instruction.Emit(node, encoder);
		encoder.Append32Bits(0);
		for (var index = 0; index < 509; index++)
			encoder.Append32Bits(0);
		emitter.Label(target.Label);
		emitter.ResolvePatches(null);
		var bytes = ((MemoryStream)code.Stream).ToArray();
		Assert.Equal(0x00001617u, BitConverter.ToUInt32(bytes, 0));
		Assert.Equal(0x80060613u, BitConverter.ToUInt32(bytes, 4));
	}

	[Fact]
	public void LoadAddress_EmitsDestinationRelativePair()
	{
		var (linker, code, _, encoder) = CreateEncoder(0x1000);
		var target = linker.DefineSymbol("target", SectionKind.Text, 4, 4, new byte[4]);
		var result = Reg(Register.A2);
		linker.SetFirst(code);
		var node = new Node(RV.LoadAddress, result, Operand.CreateLabel("target", false));
		node.Instruction.Emit(node, encoder);
		linker.FinalizeLayout();
		var bytes = ((MemoryStream)code.Stream).ToArray();
		var displacement = (long)target.VirtualAddress - (long)code.VirtualAddress;
		var upper = (displacement + 0x800) >> 12;
		var lower = displacement - (upper << 12);
		Assert.Equal(8, bytes.Length);
		Assert.Equal(0x00000617u | ((uint)upper & 0xFFFFF) << 12, BitConverter.ToUInt32(bytes, 0));
		Assert.Equal(0x00060613u | ((uint)lower & 0xFFF) << 20, BitConverter.ToUInt32(bytes, 4));
	}

	[Fact]
	public void RegisterSet_ExcludesFixedRegistersAndUsesDenseIndices()
	{
		var architecture = new Architecture();
		for (var index = 0; index < architecture.RegisterSet.Length; index++)
			Assert.Equal(index, architecture.RegisterSet[index].Index);

		Assert.DoesNotContain(Register.Zero, architecture.RegisterSet);
		Assert.DoesNotContain(Register.GP, architecture.RegisterSet);
		Assert.DoesNotContain(Register.TP, architecture.RegisterSet);
		Assert.Equal(architecture.RegisterSet.Length, architecture.RegisterSet.Distinct().Count());
		Assert.Equal(architecture.RegisterSet.Length, architecture.RegisterSet.Select(register => (register.IsFloatingPoint, register.RegisterCode)).Distinct().Count());
		Assert.Equal(18, architecture.RegisterSet.Count(register => register.IsInteger));
		Assert.Equal(20, architecture.RegisterSet.Count(register => register.IsFloatingPoint));
		Assert.DoesNotContain(Register.S1, architecture.RegisterSet);
		Assert.DoesNotContain(Register.FS2, architecture.RegisterSet);
		Assert.Equal(8u, architecture.NativePointerSize);
		Assert.Equal(16u, architecture.StackAlignment);
		Assert.Equal(243, (int)architecture.ElfMachineType);
	}
}
