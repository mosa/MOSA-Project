// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.CompilerStages;
using Mosa.Compiler.Framework.Linker.Elf;
using Mosa.Compiler.Framework.Stages;
using Mosa.Compiler.RISCV64.CompilerStages;
using Mosa.Compiler.RISCV64.Stages;
using Mosa.Utility.Configuration;

namespace Mosa.Compiler.RISCV64;

public sealed class Architecture : BaseArchitecture
{
	private static readonly PhysicalRegister[] registers =
	[
		CPURegister.RA, CPURegister.SP, CPURegister.T0, CPURegister.T1, CPURegister.T2,
		CPURegister.S0, CPURegister.A0, CPURegister.A1, CPURegister.A2,
		CPURegister.A3, CPURegister.A4, CPURegister.A5, CPURegister.A6, CPURegister.A7,
		CPURegister.T3, CPURegister.T4, CPURegister.T5, CPURegister.T6,
		CPURegister.F0, CPURegister.F1, CPURegister.F2, CPURegister.F3, CPURegister.F4,
		CPURegister.F5, CPURegister.F6, CPURegister.F7,
		CPURegister.F10, CPURegister.F11, CPURegister.F12, CPURegister.F13, CPURegister.F14,
		CPURegister.F15, CPURegister.F16, CPURegister.F17,
		CPURegister.F28, CPURegister.F29, CPURegister.F30, CPURegister.F31,
	];

	public override MachineType ElfMachineType => MachineType.RISCV;

	public override string PlatformName => "RISCV64";

	public override uint NativePointerSize => 8;

	public override uint StackAlignment => 16;

	public override PhysicalRegister[] RegisterSet => registers;

	public override PhysicalRegister StackFrameRegister => CPURegister.S0;

	public override PhysicalRegister StackPointerRegister => CPURegister.SP;

	public override PhysicalRegister ReturnRegister => CPURegister.A0;

	public override PhysicalRegister ReturnHighRegister => CPURegister.A1;

	public override PhysicalRegister ReturnFloatingPointRegister => CPURegister.FA0;

	public override PhysicalRegister FloatingPointScratchRegister => CPURegister.FT11;

	public override PhysicalRegister IntegerScratchRegister => CPURegister.T0;

	public override PhysicalRegister ProgramCounter => null;

	public override PhysicalRegister ExceptionRegister => CPURegister.T1;

	public override PhysicalRegister LeaveTargetRegister => CPURegister.T2;

	public override PhysicalRegister LinkRegister => CPURegister.RA;

	public override bool ReserveExceptionRegisters => true;

	// GP preserves the active trap frame across managed dispatch; TP owns the
	// current stack top. Neither is in RegisterSet, so allocation cannot clobber them.
	public override PhysicalRegister[] ReservedRegisters => [CPURegister.T3, CPURegister.GP, CPURegister.TP];

	public override CpuFeature GetTargetCpuFeatures(MosaSettings settings) => CpuFeature.None;

	public override bool ScheduleRuntimeRootTypes => false;

	public override void UpdateSetting(MosaSettings settings)
	{
		settings.LinkerFormat = "elf64";
	}

	public override OpcodeEncoder GetOpcodeEncoder() => new(32);

	public override void ExtendCompilerPipeline(Pipeline<BaseCompilerStage> pipeline, MosaSettings mosaSettings)
	{
		pipeline.Add(new BootStage());
		pipeline.InsertAfterFirst<LinkerLayoutStage>(new LayoutStage());
	}

	public override void ExtendMethodCompilerPipeline(Pipeline<BaseMethodCompilerStage> pipeline, MosaSettings mosaSettings)
	{
		pipeline.InsertBefore<CallStage>(new RuntimeCallStage());
		pipeline.InsertAfterFirst<StackLayoutStage>(new StackFrameAlignmentStage());
		pipeline.InsertAfterLast<PlatformIntrinsicStage>(
		[
			new IRTransformStage(),
			new PlatformTransformStage(),
		]);
		pipeline.InsertBefore<CodeGenerationStage>(new PlatformTransformStage());
	}

	public override void FinalizeMethodCompilerPipeline(Pipeline<BaseMethodCompilerStage> pipeline, MosaSettings mosaSettings)
	{
		pipeline.InsertBefore<CodeGenerationStage>(
		[
			new StackOffsetFixupStage(),
			new LongBranchStage(),
		]);
	}

	public override void InsertMoveInstruction(Context context, Operand destination, Operand source)
	{
		if (destination.IsFloatingPoint || source.IsFloatingPoint)
		{
			if (destination.IsFloatingPoint != source.IsFloatingPoint)
				throw new CompilerException("RISC-V floating-point moves require matching register classes.");
			if (destination.IsFloatingPointRegister && source.IsFloatingPointRegister)
			{
				var integer = new PhysicalRegisters(false).Allocate64(CPURegister.T0);
				var zero = new PhysicalRegisters(false).Allocate64(CPURegister.Zero);
				context.AppendInstruction(source.IsR4 ? RISCV64.FmvXW : RISCV64.FmvXD, integer, source, zero);
				context.AppendInstruction(source.IsR4 ? RISCV64.FmvWX : RISCV64.FmvDX, destination, integer, zero);
				return;
			}
			throw new CompilerException("RISC-V floating-point constants require a linker symbol.");
		}

		if (source.IsPhysicalRegister || source.IsVirtualRegister)
		{
			context.AppendInstruction(RISCV64.Addi, destination, source, Operand.Constant64_0);
			return;
		}

		if (source.IsResolvedConstant)
		{
			InsertConstant(context, destination, source.ConstantUnsigned64);
			return;
		}

		throw new NotImplementCompilerException("RISC-V unresolved constants require address materialization.");
	}

	private static void InsertConstant(Context context, Operand destination, ulong value)
	{
		var remaining = unchecked((long)value);
		if (remaining is >= -2048 and <= 2047)
		{
			var zero = new PhysicalRegisters(false).Allocate(destination.Primitive, CPURegister.Zero);
			context.AppendInstruction(RISCV64.Addi, destination, zero, Operand.CreateConstant64(value));
			return;
		}

		var digits = new int[6];
		var count = 0;
		for (var index = 0; index < digits.Length; index++)
		{
			var raw = (int)(remaining & 0xFFF);
			var digit = raw >= 0x800 ? raw - 0x1000 : raw;
			digits[index] = digit;
			remaining = (remaining - digit) >> 12;
			count++;
			if (remaining == 0)
				break;
		}

		if (remaining != 0)
			throw new CompilerException($"Unable to materialize RISC-V constant 0x{value:X16}.");
		while (count > 1 && digits[count - 1] == 0)
			count--;

		var current = digits[count - 1];
		var zeroRegister = new PhysicalRegisters(false).Allocate(destination.Primitive, CPURegister.Zero);
		context.AppendInstruction(RISCV64.Addi, destination, zeroRegister, Operand.CreateConstant64((ulong)(long)current));
		for (var index = count - 2; index >= 0; index--)
		{
			context.AppendInstruction(RISCV64.Slli, destination, destination, Operand.CreateConstant64(12));
			if (digits[index] != 0)
				context.AppendInstruction(RISCV64.Addi, destination, destination, Operand.CreateConstant64((ulong)(long)digits[index]));
		}
	}

	public override void InsertStoreInstruction(Context context, Operand destination, Operand offset, Operand value)
	{
		if (value.IsFloatingPoint)
		{
			context.AppendInstruction(value.IsR4 ? RISCV64.Fsw : RISCV64.Fsd, null, destination, offset, value);
			return;
		}
		context.AppendInstruction(value.IsInt32 ? RISCV64.Sw : RISCV64.Sd, null, destination, offset, value);
	}

	public override void InsertLoadInstruction(Context context, Operand destination, Operand source, Operand offset)
	{
		if (destination.IsFloatingPoint)
		{
			context.AppendInstruction(destination.IsR4 ? RISCV64.Flw : RISCV64.Fld, destination, source, offset);
			return;
		}
		context.AppendInstruction(destination.IsInt32 ? RISCV64.Lw : RISCV64.Ld, destination, source, offset);
	}

	public override void InsertExchangeInstruction(Context context, Operand destination, Operand source)
	{
		if (!destination.IsPhysicalRegister || !source.IsPhysicalRegister)
			throw new CompilerException("Cannot exchange non-physical registers.");
		if (destination.Register == source.Register)
			return;
		if (destination.IsFloatingPointRegister != source.IsFloatingPointRegister)
			throw new CompilerException("Cannot exchange registers from different register classes.");
		if (destination.IsFloatingPointRegister)
		{
			if (destination.IsR4 != source.IsR4)
				throw new CompilerException("Cannot exchange floating-point registers with different widths.");
			var registers = new PhysicalRegisters(false);
			var first = registers.Allocate64(CPURegister.T0);
			var second = registers.Allocate64(CPURegister.T3);
			var zero = registers.Allocate64(CPURegister.Zero);
			var moveToInteger = destination.IsR4 ? RISCV64.FmvXW : RISCV64.FmvXD;
			var moveToFloat = destination.IsR4 ? RISCV64.FmvWX : RISCV64.FmvDX;
			context.AppendInstruction(moveToInteger, first, destination, zero);
			context.AppendInstruction(moveToInteger, second, source, zero);
			context.AppendInstruction(moveToFloat, destination, second, zero);
			context.AppendInstruction(moveToFloat, source, first, zero);
			return;
		}

		context.AppendInstruction(RISCV64.Xor, destination, destination, source);
		context.AppendInstruction(RISCV64.Xor, source, source, destination);
		context.AppendInstruction(RISCV64.Xor, destination, destination, source);
	}

	public override void InsertJumpInstruction(Context context, BasicBlock destination)
	{
		context.AppendInstruction(RISCV64.J, destination);
	}

	public override bool IsInstructionMove(BaseInstruction instruction) => false;

	public override bool IsParameterStore(Node node, out Operand operand)
	{
		operand = null;
		if (node.ResultCount != 0 || node.OperandCount != 3 || !node.Instruction.IsMemoryWrite
			|| !node.Operand1.IsPhysicalRegister || node.Operand1.Register != CPURegister.S0 || !node.Operand2.IsParameter)
			return false;
		operand = node.Operand2;
		return true;
	}

	public override bool IsParameterLoad(Node node, out Operand operand)
	{
		operand = null;
		if (node.ResultCount != 1 || node.OperandCount != 2 || !node.Instruction.IsMemoryRead
			|| !node.Operand1.IsPhysicalRegister || node.Operand1.Register != CPURegister.S0 || !node.Operand2.IsParameter)
			return false;
		operand = node.Operand2;
		return true;
	}

	public override bool IsConstantIntegerLoad(Node node, out Operand operand)
	{
		operand = null;
		return false;
	}
}
