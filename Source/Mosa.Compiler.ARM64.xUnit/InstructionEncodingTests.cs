// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using System.Runtime.CompilerServices;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework.Linker;
using Mosa.Utility.Configuration;
using Xunit;
#if ARM32_TESTS
using A32 = Mosa.Compiler.ARM32.ARM32;
using A32Register = Mosa.Compiler.ARM32.CPURegister;
#else
using A64 = Mosa.Compiler.ARM64.ARM64;
using A64Register = Mosa.Compiler.ARM64.CPURegister;
using ARM64Transform = Mosa.Compiler.ARM64.Transforms.BaseARM64Transform;
#endif

#if ARM32_TESTS
namespace Mosa.Compiler.ARM32.xUnit;
#else
namespace Mosa.Compiler.ARM64.xUnit;
#endif

public class InstructionEncodingTests
{
	private static MosaLinker CreateLinker(ulong address)
	{
		var compiler = (Mosa.Compiler.Framework.Compiler)RuntimeHelpers.GetUninitializedObject(typeof(Mosa.Compiler.Framework.Compiler));
		var settings = new MosaSettings();
		settings.SetDefaultSettings();
		settings.BaseAddress = address;
		SetProperty(compiler, "MosaSettings", settings);
#if ARM32_TESTS
		SetProperty(compiler, "Architecture", new Mosa.Compiler.ARM32.Architecture());
#else
		SetProperty(compiler, "Architecture", new Mosa.Compiler.ARM64.Architecture());
#endif
		SetProperty(compiler, "LockMonitor", new LockMonitor(compiler));
		return new MosaLinker(compiler);
	}

	private static void SetProperty(object instance, string name, object value)
	{
		instance.GetType().GetField($"<{name}>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
	}

	private static uint EmitWord(Node node)
	{
		var linker = CreateLinker(0x1000);
		var code = linker.DefineSymbol("code", SectionKind.Text, 1, 0);
		var encoder = new OpcodeEncoder(32);
		_ = new CodeEmitter("code", linker, code.Stream, encoder);
		node.Instruction.Emit(node, encoder);
		return BitConverter.ToUInt32(((MemoryStream)code.Stream).ToArray());
	}

#if !ARM32_TESTS
	[Fact]
	public void ARM64LimineEntry_RestoresRequestBeforeLaterCalls()
	{
		var registers = new PhysicalRegisters(false);
		var request = registers.Allocate64(A64Register.R0);
		var target = registers.Allocate64(A64Register.R16);
		var stack = registers.Allocate64(A64Register.SP);
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		var stage = typeof(Mosa.Compiler.ARM64.CompilerStages.LimineStage);
		var append = stage.GetMethod("AppendRequestCalls", BindingFlags.NonPublic | BindingFlags.Static);

		append.Invoke(null, new object[] { context, request, target, stack, "framebuffer", "smp", "entry" });

		var nodes = new List<Node>();
		for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
			if (!node.IsEmptyOrNop)
				nodes.Add(node);

		Assert.Equal(22, nodes.Count);
		Assert.Same(A64.Str64, nodes[0].Instruction);
		Assert.Same(stack, nodes[0].Operand1);
		Assert.Equal(8ul, nodes[0].Operand2.ConstantUnsigned64);
		Assert.Same(request, nodes[0].Operand3);
		foreach (var index in new[] { 1, 8, 15 })
		{
			Assert.Same(A64.Ldr64, nodes[index].Instruction);
			Assert.Same(request, nodes[index].Result);
			Assert.Same(stack, nodes[index].Operand1);
			Assert.Equal(8ul, nodes[index].Operand2.ConstantUnsigned64);
			Assert.Same(A64.Str64, nodes[index + 1].Instruction);
			Assert.Same(stack, nodes[index + 1].Operand1);
			Assert.Equal(0ul, nodes[index + 1].Operand2.ConstantUnsigned64);
			Assert.Same(request, nodes[index + 1].Operand3);
			Assert.Same(A64.Blr, nodes[index + 6].Instruction);
		}
	}

	[Fact]
	public void ARM64WriteVectorBase_EncodesBarriersAndSystemRegister()
	{
		var linker = CreateLinker(0x1000);
		var code = linker.DefineSymbol("code", SectionKind.Text, 1, 0);
		var encoder = new OpcodeEncoder(32);
		_ = new CodeEmitter("code", linker, code.Stream, encoder);
		var registers = new PhysicalRegisters(false);
		var dataSyncBarrier = new Node(A64.Dsb, 0, 0);
		var writeVectorBase = new Node(A64.MsrVbarEl1, 1, 0)
		{
			Operand1 = registers.Allocate64(A64Register.R7)
		};
		var instructionSyncBarrier = new Node(A64.Isb, 0, 0);

		dataSyncBarrier.Instruction.Emit(dataSyncBarrier, encoder);
		writeVectorBase.Instruction.Emit(writeVectorBase, encoder);
		instructionSyncBarrier.Instruction.Emit(instructionSyncBarrier, encoder);

		var bytes = ((MemoryStream)code.Stream).ToArray();
		Assert.Equal(12, bytes.Length);
		Assert.Equal(0xD5033F9Fu, BitConverter.ToUInt32(bytes, 0));
		Assert.Equal(0xD518C007u, BitConverter.ToUInt32(bytes, 4));
		Assert.Equal(0xD5033FDFu, BitConverter.ToUInt32(bytes, 8));
	}

	[Fact]
	public void ARM64SchedulerInstructions_EncodeExpectedSystemAndControlWords()
	{
		var registers = new PhysicalRegisters(false);
		var readRegister = new Node(A64.MrsMpidrEl1, 0, 1)
		{
			Result = registers.Allocate64(A64Register.R7)
		};
		var readCounterFrequency = new Node(A64.MrsCntfrqEl0, 0, 1)
		{
			Result = registers.Allocate64(A64Register.R7)
		};
		var readInterruptAcknowledge = new Node(A64.MrsIccIar1El1, 0, 1)
		{
			Result = registers.Allocate64(A64Register.R7)
		};
		var readDaif = new Node(A64.MrsDaif, 0, 1)
		{
			Result = registers.Allocate64(A64Register.R7)
		};
		var writeEndOfInterrupt = new Node(A64.MsrIccEoir1El1, 1, 0)
		{
			Operand1 = registers.Allocate64(A64Register.R5)
		};
		var writeTimerValue = new Node(A64.MsrCntpTvalEl0, 1, 0)
		{
			Operand1 = registers.Allocate64(A64Register.R5)
		};
		var writeTimerControl = new Node(A64.MsrCntpCtlEl0, 1, 0)
		{
			Operand1 = registers.Allocate64(A64Register.R5)
		};
		var writeDaif = new Node(A64.MsrDaif, 1, 0)
		{
			Operand1 = registers.Allocate64(A64Register.R5)
		};
		var enableInterrupts = new Node(A64.DaifClr, 0, 0);
		var disableInterrupts = new Node(A64.DaifSet, 0, 0);
		var writeIccSre = new Node(A64.MsrIccSreEl1, 1, 0) { Operand1 = registers.Allocate64(A64Register.R16) };
		var writeIccPmr = new Node(A64.MsrIccPmrEl1, 1, 0) { Operand1 = registers.Allocate64(A64Register.R16) };
		var writeIccGroupEnable = new Node(A64.MsrIccIgrpen1El1, 1, 0) { Operand1 = registers.Allocate64(A64Register.R16) };
		var writeElr = new Node(A64.MsrElrEl1, 1, 0) { Operand1 = registers.Allocate64(A64Register.R16) };
		var writeSpsr = new Node(A64.MsrSpsrEl1, 1, 0) { Operand1 = registers.Allocate64(A64Register.R16) };
		var writeVbar = new Node(A64.MsrVbarEl1, 1, 0) { Operand1 = registers.Allocate64(A64Register.R7) };

		Assert.Equal(0xD53800A7u, EmitWord(readRegister));
		Assert.Equal(0xD5384247u, EmitWord(new Node(A64.MrsCurrentEl, 0, 1) { Result = registers.Allocate64(A64Register.R7) }));
		Assert.Equal(0xD5384207u, EmitWord(new Node(A64.MrsSpSel, 0, 1) { Result = registers.Allocate64(A64Register.R7) }));
		Assert.Equal(0xD50041BFu, EmitWord(new Node(A64.SelectSpEl1, 0, 0)));
		Assert.Equal(0xD53BE007u, EmitWord(readCounterFrequency));
		Assert.Equal(0xD538CC07u, EmitWord(readInterruptAcknowledge));
		Assert.Equal(0xD53B4227u, EmitWord(readDaif));
		Assert.Equal(0xD518CC25u, EmitWord(writeEndOfInterrupt));
		Assert.Equal(0xD51BE205u, EmitWord(writeTimerValue));
		Assert.Equal(0xD51BE225u, EmitWord(writeTimerControl));
		Assert.Equal(0xD51B4225u, EmitWord(writeDaif));
		Assert.Equal(0xD50342FFu, EmitWord(enableInterrupts));
		Assert.Equal(0xD50342DFu, EmitWord(disableInterrupts));
		Assert.Equal(0xD518CCB0u, EmitWord(writeIccSre));
		Assert.Equal(0xD5184610u, EmitWord(writeIccPmr));
		Assert.Equal(0xD518CCF0u, EmitWord(writeIccGroupEnable));
		Assert.Equal(0xD5184030u, EmitWord(writeElr));
		Assert.Equal(0xD5184010u, EmitWord(writeSpsr));
		Assert.Equal(0xD518C007u, EmitWord(writeVbar));
		Assert.Equal(0xD69F03E0u, EmitWord(new Node(A64.Eret, 0, 0)));
		Assert.Equal(0xD4000001u, EmitWord(new Node(A64.Svc, 1, 0) { Operand1 = Operand.CreateConstant32(0) }));
		Assert.Equal(0xD4000021u, EmitWord(new Node(A64.Svc, 1, 0) { Operand1 = Operand.CreateConstant32(1) }));
	}

	[Fact]
	public void ARM64SchedulerSystemCall_UsesDispatchVectorThree()
	{
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		context.SetInstruction(IR.IntrinsicMethodCall);
		var intrinsicMethods = typeof(A64).Assembly.GetType("Mosa.Compiler.ARM64.Intrinsic.IntrinsicMethods");
		var handler = intrinsicMethods.GetMethod("TriggerSchedulerSystemCall", BindingFlags.NonPublic | BindingFlags.Static);

		handler.Invoke(null, new object[] { context, new Transform() });

		Assert.Same(A64.Svc, context.Instruction);
		Assert.Equal(3u, context.Operand1.ConstantUnsigned32);
		Assert.Equal(0xD4000061u, EmitWord(context.Node));
	}

	[Fact]
	public void ARM64UseCurrentStackForExceptions_PreservesStackAcrossSelection()
	{
		var registers = new PhysicalRegisters(false);
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		var transform = new Transform();
		SetProperty(transform, "PhysicalRegisters", registers);
		var intrinsicMethods = typeof(A64).Assembly.GetType("Mosa.Compiler.ARM64.Intrinsic.IntrinsicMethods");
		var method = intrinsicMethods.GetMethod("UseCurrentStackForExceptions", BindingFlags.NonPublic | BindingFlags.Static);

		method.Invoke(null, new object[] { context, transform });

		var first = block.AfterFirst;
		Assert.Equal(0x910003F0u, EmitWord(first));
		Assert.Equal(0xD50041BFu, EmitWord(first.Next));
		Assert.Equal(0x9100021Fu, EmitWord(first.Next.Next));
	}

	[Fact]
	public void ARM64SwitchContext_ExpandsIntoCatalogInstructions()
	{
		var linker = CreateLinker(0x1000);
		var code = linker.DefineSymbol("code", SectionKind.Text, 1, 0);
		var encoder = new OpcodeEncoder(32);
		_ = new CodeEmitter("code", linker, code.Stream, encoder);
		var registers = new PhysicalRegisters(false);
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);
		context.SetInstruction(A64.Svc, null, registers.Allocate64(A64Register.R6));
		var transform = new Transform();
		SetProperty(transform, "PhysicalRegisters", registers);
		var intrinsicMethods = typeof(A64).Assembly.GetType("Mosa.Compiler.ARM64.Intrinsic.IntrinsicMethods");
		var switchContext = intrinsicMethods.GetMethod("SwitchContext", BindingFlags.NonPublic | BindingFlags.Static);

		switchContext.Invoke(null, new object[] { context, transform });

		for (var node = block.First.Next; node != block.Last; node = node.Next)
			node.Instruction.Emit(node, encoder);

		var bytes = ((MemoryStream)code.Stream).ToArray();
		Assert.Equal(96, bytes.Length);
		Assert.Equal(0xF9408FF0u, BitConverter.ToUInt32(bytes, 4));
		Assert.Equal(0xF94093F0u, BitConverter.ToUInt32(bytes, 12));
		Assert.Equal(0xF9407BFEu, BitConverter.ToUInt32(bytes, 19 * 4));
		Assert.Equal(0xD69F03E0u, BitConverter.ToUInt32(bytes, 23 * 4));
	}

#endif

	[Fact]
	public void Clz_EncodesBothArchitecturesAndWidths()
	{
		#if ARM32_TESTS
		var arm32 = new PhysicalRegisters(true);
		var a = new Node(A32.Clz, arm32.Allocate32(A32Register.R3), arm32.Allocate32(A32Register.R4)) { ConditionCode = ConditionCode.Always };
		Assert.Equal(0xE16F3F14u, EmitWord(a));
#else
		var arm64 = new PhysicalRegisters(false);
		var w = new Node(A64.Clz32, arm64.Allocate32(A64Register.R3), arm64.Allocate32(A64Register.R4));
		var x = new Node(A64.Clz64, arm64.Allocate64(A64Register.R3), arm64.Allocate64(A64Register.R4));
		Assert.Equal(0x5AC01083u, EmitWord(w));
		Assert.Equal(0xDAC01083u, EmitWord(x));
#endif
	}

#if !ARM32_TESTS
	[Fact]
	public void ARM64ReverseSignedHalfword_EmitsReverseThenSignExtend()
	{
		var linker = CreateLinker(0x1000);
		var code = linker.DefineSymbol("code", SectionKind.Text, 1, 0);
		var encoder = new OpcodeEncoder(32);
		_ = new CodeEmitter("code", linker, code.Stream, encoder);
		var registers = new PhysicalRegisters(false);
		var result = registers.Allocate32(A64Register.R3);
		var source = registers.Allocate32(A64Register.R4);
		var node = new Node(A64.Revsh32, result, source);
		node.Instruction.Emit(node, encoder);
		var bytes = ((MemoryStream)code.Stream).ToArray();
		Assert.Equal(8, bytes.Length);
		Assert.Equal(0x5AC00483u, BitConverter.ToUInt32(bytes, 0));
		Assert.Equal(0x13003C63u, BitConverter.ToUInt32(bytes, 4));
		Assert.Equal(0x93407C83u, EmitWord(new Node(A64.Sxtw64, registers.Allocate64(A64Register.R3), source)));
	}
#endif

#if ARM32_TESTS
	[Fact]
	public void ARM32BranchExchange_EncodesRegisterInLowNibble()
	{
		var registers = new PhysicalRegisters(true);
		var r0 = registers.Allocate32(A32Register.R0);
		var r2 = registers.Allocate32(A32Register.R2);
		var lr = registers.Allocate32(A32Register.LR);
		var branchR0 = new Node(A32.Bx) { Operand1 = r0, ConditionCode = ConditionCode.Always };
		var branchR2 = new Node(A32.Bx) { Operand1 = r2, ConditionCode = ConditionCode.Always };
		var branchLr = new Node(A32.Bx) { Operand1 = lr, ConditionCode = ConditionCode.Always };

		Assert.Equal(0xE12FFF10u, EmitWord(branchR0));
		Assert.Equal(0xE12FFF12u, EmitWord(branchR2));
		Assert.Equal(0xE12FFF1Eu, EmitWord(branchLr));
	}

	[Fact]
	public void ARM32MemoryAddresses_EncodeOffsetWithoutWriteback()
	{
		var registers = new PhysicalRegisters(true);
		var r0 = registers.Allocate32(A32Register.R0);
		var r1 = registers.Allocate32(A32Register.R1);
		var r2 = registers.Allocate32(A32Register.R2);
		var load = new Node(A32.Ldr32, r0, r1, Operand.CreateConstant32(12)) { ConditionCode = ConditionCode.Always, IsUpDirection = true };
		var loadRegister = new Node(A32.Ldr32, r0, r1, r2) { ConditionCode = ConditionCode.Always, IsUpDirection = true };
		var half = new Node(A32.Ldr16, r0, r1, Operand.CreateConstant32(254)) { ConditionCode = ConditionCode.Always, IsUpDirection = true };
		var store = new Node(A32.Str32) { Operand1 = r1, Operand2 = r2, Operand3 = r0, ConditionCode = ConditionCode.Always, IsUpDirection = true };
		var byteStore = new Node(A32.Str8) { Operand1 = r1, Operand2 = Operand.CreateConstant32(12), Operand3 = r0, ConditionCode = ConditionCode.Always, IsUpDirection = true };
		var halfStore = new Node(A32.Str16) { Operand1 = r1, Operand2 = Operand.CreateConstant32(254), Operand3 = r0, ConditionCode = ConditionCode.Always, IsUpDirection = true };
		Assert.Equal(0xE591000Cu, EmitWord(load));
		Assert.Equal(0xE7910002u, EmitWord(loadRegister));
		Assert.Equal(0xE1D10FBEu, EmitWord(half));
		Assert.Equal(0xE7810002u, EmitWord(store));
		Assert.Equal(0xE5C1000Cu, EmitWord(byteStore));
		Assert.Equal(0xE1C10FBEu, EmitWord(halfStore));
	}

	[Fact]
	public void ARM32Materialization_UsesMvnForComplementedImmediate()
	{
		var transform = new Transform();
		SetProperty(transform, "VirtualRegisters", new VirtualRegisters(true));
		var block = new BasicBlocks().CreateBlock();
		block.AfterFirst.SetInstruction(IR.Nop);
		var result = Mosa.Compiler.ARM32.Transforms.BaseIR.BaseIRTransform.MoveConstantToRegister(transform, new Context(block.AfterFirst), Operand.CreateConstant32(0xFFFFFF00));
		Assert.Same(A32.Mvn, block.AfterFirst.Instruction);
		Assert.Same(result, block.AfterFirst.Result);
		Assert.Equal(0xFFu, block.AfterFirst.Operand1.ConstantUnsigned32);
		Assert.Same(IR.Nop, block.AfterFirst.Next.Instruction);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(65535)]
	[InlineData(65536)]
	[InlineData(0x12345678)]
	[InlineData(-8)]
	[InlineData(-65537)]
	[InlineData(-0x12345678)]
	[InlineData(int.MinValue)]
	[InlineData(int.MaxValue)]
	public void ARM32Materialization_LateResolvedStackOffsetReconstructsValue(int offset)
	{
		var stack = new LocalStack(true);
		var local = stack.Allocate32();
		var transform = new Transform();
		SetProperty(transform, "VirtualRegisters", new VirtualRegisters(true));
		var block = new BasicBlocks().CreateBlock();
		block.AfterFirst.SetInstruction(IR.Nop);
		var result = Mosa.Compiler.ARM32.Transforms.BaseIR.BaseIRTransform.MoveConstantToRegister(transform, new Context(block.AfterFirst), local);
		var movw = block.AfterFirst;
		var movt = movw.Next;
		Assert.Same(A32.Movw, movw.Instruction);
		Assert.Same(A32.Movt, movt.Instruction);
		Assert.Same(result, movt.Operand1);
		Assert.Same(local, movw.Operand1);
		Assert.Same(local, movt.Operand2);
		var register = new PhysicalRegisters(true).Allocate32(A32Register.R2);
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A32.Movw, register, local) { ConditionCode = ConditionCode.Always }));
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A32.Movt, register, register, local) { ConditionCode = ConditionCode.Always }));
		local.Offset = offset;
		SetProperty(local, "IsResolved", true);
		var low = EmitWord(new Node(A32.Movw, register, local) { ConditionCode = ConditionCode.Always });
		var high = EmitWord(new Node(A32.Movt, register, register, local) { ConditionCode = ConditionCode.Always });
		var actual = ((low >> 4) & 0xF000) | (low & 0xFFF) | (((high >> 4) & 0xF000) | (high & 0xFFF)) << 16;
		Assert.Equal(unchecked((uint)offset), actual);
	}
#endif

#if !ARM32_TESTS
	[Theory]
	[InlineData(0UL)]
	[InlineData(0x12345678UL)]
	[InlineData(0xFEDCBA9876543210UL)]
	[InlineData(ulong.MaxValue)]
	public void ARM64Materialization_EmittedSequenceReconstructsConstant(ulong bits)
	{
		var transform = new Transform();
		SetProperty(transform, "VirtualRegisters", new VirtualRegisters(false));
		var block = new BasicBlocks().CreateBlock();
		block.AfterFirst.SetInstruction(IR.Nop);
		var result = ARM64Transform.MoveConstantToRegister(transform, new Context(block.AfterFirst), Operand.CreateConstant64(bits));
		Assert.True(result.IsInt64);
		var registers = new PhysicalRegisters(false);
		var physical = registers.Allocate64(A64Register.R3);
		ulong actual = 0;
		for (var node = block.AfterFirst; node.Instruction != IR.Nop; node = node.Next)
		{
			Assert.Same(result, node.Result);
			var immediate = node.OperandCount == 1 ? node.Operand1 : node.Operand2;
			if (node.OperandCount == 2)
				Assert.Same(result, node.Operand1);
			var encoded = node.OperandCount == 1 ? new Node(node.Instruction, physical, immediate) : new Node(node.Instruction, physical, physical, immediate);
			var word = EmitWord(encoded);
			var shift = (int)((word >> 21) & 3) * 16;
			var mask = 0xFFFFUL << shift;
			actual = (actual & ~mask) | (((ulong)(word >> 5) & 0xFFFF) << shift);
		}
		Assert.Equal(bits, actual);
	}

	[Theory]
	[InlineData(-256, true)]
	[InlineData(255, true)]
	[InlineData(256, true)]
	[InlineData(257, false)]
	[InlineData(16380, true)]
	[InlineData(16384, false)]
	public void ARM64LoadOffset_UsesImmediateOnlyForEncodableAddresses(int offset, bool immediate)
	{
		var transform = new Transform();
		var virtuals = new VirtualRegisters(false);
		SetProperty(transform, "VirtualRegisters", virtuals);
		var result = virtuals.Allocate32();
		var address = virtuals.Allocate64();
		var block = new BasicBlocks().CreateBlock();
		block.AfterFirst.SetInstruction(IR.Nop);
		var context = new Context(block.AfterFirst);
		ARM64Transform.TransformLoad(transform, context, A64.Ldr32, result, address, Operand.CreateConstant32(offset));
		Assert.Equal(immediate, context.Operand2.IsResolvedConstant);
		if (immediate)
			Assert.Equal((long)offset, context.Operand2.ConstantSigned64);
		else
			Assert.True(context.Operand2.IsVirtualRegister);
	}

	[Fact]
	public void ARM64LoadOffset_SignExtends32BitRegister()
	{
		var transform = new Transform();
		var virtuals = new VirtualRegisters(false);
		SetProperty(transform, "VirtualRegisters", virtuals);
		var result = virtuals.Allocate32();
		var address = virtuals.Allocate64();
		var offset = virtuals.Allocate32();
		var block = new BasicBlocks().CreateBlock();
		block.AfterFirst.SetInstruction(IR.Nop);
		var context = new Context(block.AfterFirst);
		ARM64Transform.TransformLoad(transform, context, A64.Ldr32, result, address, offset);
		Assert.Same(A64.Sxtw64, block.AfterFirst.Instruction);
		Assert.Same(offset, block.AfterFirst.Operand1);
		Assert.Same(block.AfterFirst.Result, context.Operand2);
		Assert.True(context.Operand2.IsInt64);
	}

	[Fact]
	public void ARM64Materialization_Uses32BitOperationsFor32BitValues()
	{
		var transform = new Transform();
		SetProperty(transform, "VirtualRegisters", new VirtualRegisters(false));
		var block = new BasicBlocks().CreateBlock();
		block.AfterFirst.SetInstruction(IR.Nop);
		var result = ARM64Transform.MoveConstantToRegister(transform, new Context(block.AfterFirst), Operand.CreateConstant32(0xFEDCBA98));
		Assert.True(result.IsInt32);
		Assert.Same(A64.Movw32, block.AfterFirst.Instruction);
		Assert.Same(A64.Movt32, block.AfterFirst.Next.Instruction);
		Assert.Same(result, block.AfterFirst.Next.Operand1);
		Assert.Same(IR.Nop, block.AfterFirst.Next.Next.Instruction);
	}

#endif

#if !ARM32_TESTS
	[Fact]
	public void ARM64AllocatorOperations_EmitWidthAndClassCorrectInstructions()
	{
		var architecture = new Mosa.Compiler.ARM64.Architecture();
		var registers = new PhysicalRegisters(false);
		var frame = registers.Allocate64(A64Register.FP);
		var destination32 = registers.Allocate32(A64Register.R0);
		var source32 = registers.Allocate32(A64Register.R1);
		var destination64 = registers.Allocate64(A64Register.R2);
		var source64 = registers.Allocate64(A64Register.R3);
		var destinationR4 = registers.AllocateR4(A64Register.d0);
		var sourceR4 = registers.AllocateR4(A64Register.d1);
		var destinationR8 = registers.AllocateR8(A64Register.d2);
		var sourceR8 = registers.AllocateR8(A64Register.d3);
		var block = new BasicBlocks().CreateBlock();
		var target = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);

		architecture.InsertMoveInstruction(context, destination32, source32);
		architecture.InsertMoveInstruction(context, destination64, source64);
		architecture.InsertMoveInstruction(context, destinationR4, sourceR4);
		architecture.InsertMoveInstruction(context, destinationR8, sourceR8);
		architecture.InsertStoreInstruction(context, frame, Operand.CreateConstant64(-8), source64);
		architecture.InsertLoadInstruction(context, destination32, frame, Operand.CreateConstant64(-8));
		architecture.InsertJumpInstruction(context, target);

		Assert.Equal(new BaseInstruction[] { A64.Mov32, A64.Mov64, A64.FMov32, A64.FMov64, A64.Str64, A64.Ldr32, A64.B },
			EnumerateInstructions(block).ToArray());
		Assert.Same(target, block.Last.Previous.BranchTarget1);
		Assert.True(architecture.IsInstructionMove(A64.Mov32));
		Assert.True(architecture.IsInstructionMove(A64.Mov64));
		Assert.True(architecture.IsInstructionMove(A64.FMov32));
		Assert.True(architecture.IsInstructionMove(A64.FMov64));
		Assert.False(architecture.IsInstructionMove(A64.Movw32));
	}

	[Fact]
	public void ARM64AllocatorOperations_MaterializeLargeIntegerConstants()
	{
		var architecture = new Mosa.Compiler.ARM64.Architecture();
		var registers = new PhysicalRegisters(false);
		var destination32 = registers.Allocate32(A64Register.R0);
		var destination64 = registers.Allocate64(A64Register.R1);
		var block = new BasicBlocks().CreateBlock();
		var context = new Context(block.AfterFirst);

		architecture.InsertMoveInstruction(context, destination32, Operand.CreateConstant32(0xFEDCBA98));
		architecture.InsertMoveInstruction(context, destination64, Operand.CreateConstant64(0xFEDCBA9876543210));

		Assert.Equal(new BaseInstruction[]
		{
			A64.Movw32, A64.Movt32,
			A64.Movw64, A64.Movt64, A64.Movt64Lsl32, A64.Movt64Lsl48,
		}, EnumerateInstructions(block).ToArray());
	}

	private static IEnumerable<BaseInstruction> EnumerateInstructions(BasicBlock block)
	{
		for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
			if (!node.IsEmpty)
				yield return node.Instruction;
	}
#endif

	[Fact]
	public void MoveKeep_RejectsDifferentPhysicalRegisters()
	{
		#if ARM32_TESTS
		var arm32 = new PhysicalRegisters(true);
		var a = arm32.Allocate32(A32Register.R1);
		var b = arm32.Allocate32(A32Register.R2);
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A32.Movt, a, b, Operand.CreateConstant32(1))));
#else
		var registers = new PhysicalRegisters(false);
		var r1 = registers.Allocate64(A64Register.R1);
		var r2 = registers.Allocate64(A64Register.R2);
		Assert.Throws<CompilerException>(() => EmitWord(new Node(A64.Movt64, r1, r2, Operand.CreateConstant32(1))));
#endif
	}

#if !ARM32_TESTS
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ARM64SymbolSequence_LinksAllFourLanesAndAddend(bool staticField)
	{
		const ulong address = 0x123456789ABC0000UL;
		var linker = CreateLinker(address);
		var target = linker.DefineSymbol("target", SectionKind.Text, 1, 4);
		linker.SetFirst(target);
		var code = linker.DefineSymbol("code", SectionKind.Text, 1, 0);
		var encoder = new OpcodeEncoder(32);
		_ = new CodeEmitter("code", linker, code.Stream, encoder);
		var symbol = CreateSymbol(staticField, false);
		symbol.Offset = 0x12345;
		var transform = new Transform();
		SetProperty(transform, "VirtualRegisters", new VirtualRegisters(false));
		var block = new BasicBlocks().CreateBlock();
		block.AfterFirst.SetInstruction(IR.Nop);
		var result = ARM64Transform.MoveConstantToRegister(transform, new Context(block.AfterFirst), symbol);
		Assert.Equal(symbol.Primitive, result.Primitive);
		var physical = new PhysicalRegisters(false).Allocate(result, A64Register.R3);
		var count = 0;
		for (var node = block.AfterFirst; node.Instruction != IR.Nop; node = node.Next)
		{
			Assert.Same(result, node.Result);
			var encoded = node.OperandCount == 1 ? new Node(node.Instruction, physical, node.Operand1) : new Node(node.Instruction, physical, physical, node.Operand2);
			if (node.OperandCount == 2)
				Assert.Same(result, node.Operand1);
			encoded.Instruction.Emit(encoded, encoder);
			count++;
		}
		Assert.Equal(4, count);
		linker.FinalizeLayout();
		var bytes = ((MemoryStream)code.Stream).ToArray();
		ulong actual = 0;
		for (var i = 0; i < 4; i++)
			actual |= ((ulong)(BitConverter.ToUInt32(bytes, i * 4) >> 5) & 0xFFFF) << (16 * i);
		Assert.Equal(address + 0x12345, actual);
	}
#else
	[Fact]
	public void ActualARM32Instructions_EncodeAndPatchBAndBl()
	{
		var linker = CreateLinker(0x1000);
		var symbolTarget = linker.DefineSymbol("target", SectionKind.Text, 1, 4);
		linker.SetFirst(symbolTarget);
		var code = linker.DefineSymbol("code", SectionKind.Text, 1, 0);
		var encoder = new OpcodeEncoder(32);
		_ = new CodeEmitter("code", linker, code.Stream, encoder);
		var symbol = Operand.CreateLabel("target", false);
		var emitter = new CodeEmitter("code", linker, code.Stream, encoder);
		var blocks = new BasicBlocks();
		var target = blocks.CreateBlock();
		var branch = new Node(A32.B, ConditionCode.NotEqual, target);
		((Mosa.Compiler.ARM32.ARM32Instruction)branch.Instruction).Emit(branch, encoder);
		symbol.Offset = 4;
		var call = new Node(A32.Bl) { Operand1 = symbol };
		((Mosa.Compiler.ARM32.ARM32Instruction)call.Instruction).Emit(call, encoder);
		emitter.Label(target.Label);
		emitter.ResolvePatches(null);
		linker.FinalizeLayout();
		var bytes = ((MemoryStream)code.Stream).ToArray();
		Assert.Equal(0x1A000000u, BitConverter.ToUInt32(bytes, 0));
		Assert.Equal(0xEBFFFFFDu, BitConverter.ToUInt32(bytes, 4));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ARM32SymbolSequence_LinksSplitMovwMovtAndAddend(bool staticField)
	{
		const uint address = 0x12340000;
		var linker = CreateLinker(address);
		var target = linker.DefineSymbol("target", SectionKind.Text, 1, 4);
		linker.SetFirst(target);
		var code = linker.DefineSymbol("code", SectionKind.Text, 1, 0);
		var encoder = new OpcodeEncoder(32);
		_ = new CodeEmitter("code", linker, code.Stream, encoder);
		var symbol = CreateSymbol(staticField, true);
		symbol.Offset = 0xABCD;
		var physical = new PhysicalRegisters(true).Allocate32(A32Register.R3);
		var low = new Node(A32.Movw, physical, symbol) { ConditionCode = ConditionCode.Always };
		var high = new Node(A32.Movt, physical, physical, symbol) { ConditionCode = ConditionCode.Always };
		low.Instruction.Emit(low, encoder);
		high.Instruction.Emit(high, encoder);
		linker.FinalizeLayout();
		var bytes = ((MemoryStream)code.Stream).ToArray();
		var lowWord = BitConverter.ToUInt32(bytes, 0);
		var highWord = BitConverter.ToUInt32(bytes, 4);
		var lowBits = ((lowWord >> 4) & 0xF000) | (lowWord & 0xFFF);
		var highBits = ((highWord >> 4) & 0xF000) | (highWord & 0xFFF);
		Assert.Equal(address + 0xABCDu, lowBits | (highBits << 16));
	}
#endif

	private static Operand CreateSymbol(bool staticField, bool is32)
	{
		if (!staticField)
			return Operand.CreateLabel("target", is32);
		var field = (Mosa.Compiler.MosaTypeSystem.MosaField)RuntimeHelpers.GetUninitializedObject(typeof(Mosa.Compiler.MosaTypeSystem.MosaField));
		typeof(Mosa.Compiler.MosaTypeSystem.MosaUnit).GetProperty("FullName").SetValue(field, "target");
		return Operand.CreateStaticField(is32 ? PrimitiveType.Int32 : PrimitiveType.ManagedPointer, field);
	}
}
