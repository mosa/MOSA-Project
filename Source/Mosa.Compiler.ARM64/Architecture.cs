// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM64.CompilerStages;
using Mosa.Compiler.ARM64.Stages;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.CompilerStages;
using Mosa.Compiler.Framework.Linker.Elf;
using Mosa.Compiler.Framework.Stages;
using Mosa.Utility.Configuration;

namespace Mosa.Compiler.ARM64;

/// <summary>
/// ARM64 Architecture
/// </summary>
public sealed class Architecture : BaseArchitecture
{
	/// <summary>
	/// Gets the type of the elf machine.
	/// </summary>
	// The ELF ABI identifies ARM64 as EM_AARCH64 (MachineType.AArch64).
	public override MachineType ElfMachineType => MachineType.AArch64;

	/// <summary>
	/// Gets the name of the platform.
	/// </summary>
	public override string PlatformName => "ARM64";

	/// <summary>
	/// Gets the register set of the architecture.
	/// </summary>
	private static readonly PhysicalRegister[] registers = new PhysicalRegister[]
	{
		////////////////////////////////////////////////////////
		// 64-bit general purpose registers
		////////////////////////////////////////////////////////
		CPURegister.R0,
		CPURegister.R1,
		CPURegister.R2,
		CPURegister.R3,
		CPURegister.R4,
		CPURegister.R5,
		CPURegister.R6,
		CPURegister.R7,
		CPURegister.R8,
		CPURegister.R9,
		CPURegister.R10,
		CPURegister.R11,
		CPURegister.R12,
		CPURegister.R13,
		CPURegister.R14,
		CPURegister.R15,
		CPURegister.R16,
		CPURegister.R17,
		CPURegister.R18,
		CPURegister.R19,
		CPURegister.R20,
		CPURegister.R21,
		CPURegister.R22,
		CPURegister.R23,
		CPURegister.R24,
		CPURegister.R25,
		CPURegister.R26,
		CPURegister.R27,
		CPURegister.R28,
		CPURegister.R29,
		CPURegister.R30,
		CPURegister.R31,

		////////////////////////////////////////////////////////
		// Floating Point 128-bit floating point registers
		////////////////////////////////////////////////////////
		CPURegister.d0,
		CPURegister.d1,
		CPURegister.d2,
		CPURegister.d3,
		CPURegister.d4,
		CPURegister.d5,
		CPURegister.d6,
		CPURegister.d7,
		CPURegister.d8,
		CPURegister.d9,
		CPURegister.d10,
		CPURegister.d11,
		CPURegister.d12,
		CPURegister.d13,
		CPURegister.d14,
		CPURegister.d15,
		CPURegister.d16,
		CPURegister.d17,
		CPURegister.d18,
		CPURegister.d19,
		CPURegister.d20,
		CPURegister.d21,
		CPURegister.d22,
		CPURegister.d23,
		CPURegister.d24,
		CPURegister.d25,
		CPURegister.d26,
		CPURegister.d27,
		CPURegister.d28,
		CPURegister.d29,
		CPURegister.d30,
		CPURegister.d31,
	};

	/// <summary>
	/// Gets the native size of architecture in bytes.
	/// </summary>
	/// <value>This property always returns 8.</value>
	public override uint NativePointerSize => 8;

	public override uint StackAlignment => 16;

	/// <summary>
	/// Retrieves the register set of the ARM64 platform.
	/// </summary>
	public override PhysicalRegister[] RegisterSet => registers;

	/// <summary>
	/// Retrieves the stack frame register of the ARM64.
	/// </summary>
	public override PhysicalRegister StackFrameRegister => CPURegister.FP;

	/// <summary>
	/// Retrieves the stack pointer register of the ARM64.
	/// </summary>
	public override PhysicalRegister StackPointerRegister => CPURegister.SP;

	/// <summary>
	/// Gets the return register.
	/// </summary>
	public override PhysicalRegister ReturnRegister => CPURegister.R0;

	public override PhysicalRegister LinkRegister => CPURegister.LR;

	/// <summary>
	/// Gets the return register for the high portion of the 64bit result.
	/// </summary>
	public override PhysicalRegister ReturnHighRegister => CPURegister.R1;

	/// <summary>
	/// Gets the return floating point register.
	/// </summary>
	public override PhysicalRegister ReturnFloatingPointRegister => CPURegister.d0;

	public override PhysicalRegister FloatingPointScratchRegister => CPURegister.d31;

	public override PhysicalRegister IntegerScratchRegister => CPURegister.R16;

	/// <summary>
	/// Retrieves the exception register of the architecture.
	/// </summary>
	public override PhysicalRegister ExceptionRegister => CPURegister.R8;

	/// <summary>
	/// Gets the finally return block register.
	/// </summary>
	public override PhysicalRegister LeaveTargetRegister => CPURegister.R9;

	/// <summary>
	/// Retrieves the program counter register of the ARM64.
	/// </summary>
	public override PhysicalRegister ProgramCounter => null;

	/// <summary>
	/// Updates the setting.
	/// </summary>
	/// <param name="settings">The settings.</param>
	public override void UpdateSetting(MosaSettings settings)
	{
		// ARM64 relocations and ELF structures are only defined for ELF64.
		settings.LinkerFormat = "elf64";
	}

	/// <summary>
	/// Gets the opcode encoder.
	/// </summary>
	public override OpcodeEncoder GetOpcodeEncoder()
	{
		return new OpcodeEncoder(32);
	}

	/// <summary>
	/// Extends the compiler pipeline with ARM64 specific stages.
	/// </summary>
	/// <param name="pipeline">The pipeline to extend.</param>
	public override void ExtendCompilerPipeline(Pipeline<BaseCompilerStage> pipeline, MosaSettings mosaSettings)
	{
		if (mosaSettings.ImageFirmware == "uefi")
			pipeline.InsertAfterFirst<TypeInitializerStage>(new LimineStage());
	}

	/// <summary>
	/// Extends the method compiler pipeline with ARM64 specific stages.
	/// </summary>
	/// <param name="pipeline">The method compiler pipeline to extend.</param>
	/// <param name="mosaSettings">The compiler options.</param>
	public override void ExtendMethodCompilerPipeline(Pipeline<BaseMethodCompilerStage> pipeline, MosaSettings mosaSettings)
	{
		pipeline.InsertBefore<CallStage>(
			new RuntimeCallStage()
		);

		pipeline.InsertAfterFirst<StackLayoutStage>(
			new StackFrameAlignmentStage()
		);

		pipeline.InsertAfterFirst<StackFrameAlignmentStage>(
			new StackOffsetFixupStage()
		);

		pipeline.InsertAfterLast<PlatformIntrinsicStage>(
		[
			new AdvanceTransformStage(),
			new IRTransformStage(),
			mosaSettings.PlatformOptimizations ? new Stages.OptimizationStage() : null,
			new PlatformTransformStage(),
		]);

		pipeline.InsertBefore<CodeGenerationStage>(
		[
			new PlatformTransformStage(),
			mosaSettings.PlatformOptimizations ? new Stages.OptimizationStage() : null,
		]);

		//pipeline.InsertBefore<GreedyRegisterAllocatorStage>(
		//	new StopStage()
		//);
	}

	/// <summary>
	/// Create platform move.
	/// </summary>
	/// <param name="context">The context.</param>
	/// <param name="destination">The destination.</param>
	/// <param name="source">The source.</param>
	/// <exception cref="NotImplementCompilerException"></exception>
	public override void InsertMoveInstruction(Context context, Operand destination, Operand source)
	{
		if (!destination.IsFloatingPoint && source.IsResolvedConstant && !source.IsOnStack)
		{
			var bits = source.ConstantUnsigned64;
			var wide = !destination.IsInt32;
			context.AppendInstruction(wide ? ARM64.Movw64 : ARM64.Movw32, destination, Operand.CreateConstant32((uint)(bits & 0xFFFF)));
			if (!wide || (bits >> 16) != 0)
				context.AppendInstruction(wide ? ARM64.Movt64 : ARM64.Movt32, destination, destination, Operand.CreateConstant32((uint)((bits >> 16) & 0xFFFF)));
			if (wide && (bits >> 32) != 0)
				context.AppendInstruction(ARM64.Movt64Lsl32, destination, destination, Operand.CreateConstant32((uint)((bits >> 32) & 0xFFFF)));
			if (wide && (bits >> 48) != 0)
				context.AppendInstruction(ARM64.Movt64Lsl48, destination, destination, Operand.CreateConstant32((uint)(bits >> 48)));
			return;
		}

		BaseInstruction instruction;

		if (destination.IsR4)
			instruction = ARM64.FMov32;
		else if (destination.IsR8)
			instruction = ARM64.FMov64;
		else
			instruction = destination.IsInt32 ? ARM64.Mov32 : ARM64.Mov64;

		context.AppendInstruction(instruction, destination, source);
	}

	public override void InsertStoreInstruction(Context context, Operand destination, Operand offset, Operand value)
	{
		BaseInstruction instruction;

		if (value.IsR4)
			instruction = ARM64.FStr32;
		else if (value.IsR8)
			instruction = ARM64.FStr64;
		else
			instruction = value.IsInt32 ? ARM64.Str32 : ARM64.Str64;

		context.AppendInstruction(instruction, null, destination, offset, value);
	}

	public override void InsertZeroStackReference(Context context, Operand stackFrame, int offset)
	{
		if (stackFrame == null || !stackFrame.IsPhysicalRegister || stackFrame.Register != StackFrameRegister && stackFrame.Register != StackPointerRegister)
			throw new CompilerException($"ARM64 zero-reference store requires an FP or SP base: {context}");

		var registers = new PhysicalRegisters(false);
		var zero = registers.Allocate64(CPURegister.ZERO);
		if (offset is >= -256 and <= 255 || offset >= 0 && offset % 8 == 0 && offset <= 32760)
		{
			context.AppendInstruction(ARM64.Str64, null, stackFrame, Operand.CreateConstant64(offset), zero);
			return;
		}

		var scratch = registers.Allocate64(IntegerScratchRegister);
		var bits = unchecked((ulong)(long)offset);
		context.AppendInstruction(ARM64.Movw64, scratch, Operand.CreateConstant32((uint)(bits & 0xFFFF)));
		context.AppendInstruction(ARM64.Movt64, scratch, scratch, Operand.CreateConstant32((uint)((bits >> 16) & 0xFFFF)));
		context.AppendInstruction(ARM64.Movt64Lsl32, scratch, scratch, Operand.CreateConstant32((uint)((bits >> 32) & 0xFFFF)));
		context.AppendInstruction(ARM64.Movt64Lsl48, scratch, scratch, Operand.CreateConstant32((uint)(bits >> 48)));
		context.AppendInstruction(ARM64.AddExtended64, scratch, stackFrame, scratch);
		context.AppendInstruction(ARM64.Str64, null, scratch, Operand.Constant64_0, zero);
	}

	/// <summary>
	/// Inserts the load instruction.
	/// </summary>
	/// <param name="context">The context.</param>
	/// <param name="destination">The destination.</param>
	/// <param name="source">The source.</param>
	/// <param name="offset">The offset.</param>
	/// <exception cref="NotImplementCompilerException"></exception>
	public override void InsertLoadInstruction(Context context, Operand destination, Operand source, Operand offset)
	{
		BaseInstruction instruction;

		if (destination.IsR4)
			instruction = ARM64.FLdr32;
		else if (destination.IsR8)
			instruction = ARM64.FLdr64;
		else
			instruction = destination.IsInt32 ? ARM64.Ldr32 : ARM64.Ldr64;

		context.AppendInstruction(instruction, destination, source, offset);
	}

	/// <summary>
	/// Creates the swap.
	/// </summary>
	/// <param name="context">The context.</param>
	/// <param name="destination">The destination.</param>
	/// <param name="source">The source.</param>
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
			var physicalRegisters = new PhysicalRegisters(false);
			var destinationScratch = physicalRegisters.Allocate(destination, FloatingPointScratchRegister);
			var sourceScratch = physicalRegisters.Allocate(source, FloatingPointScratchRegister);
			var destinationMove = destination.IsR4 ? ARM64.FMov32 : ARM64.FMov64;
			var sourceMove = source.IsR4 ? ARM64.FMov32 : ARM64.FMov64;

			context.AppendInstruction(destinationMove, destinationScratch, destination);
			context.AppendInstruction(destinationMove, destination, source);
			context.AppendInstruction(sourceMove, source, sourceScratch);
			return;
		}

		context.AppendInstruction(ARM64.Eor64, destination, destination, source);
		context.AppendInstruction(ARM64.Eor64, source, source, destination);
		context.AppendInstruction(ARM64.Eor64, destination, destination, source);
	}

	/// <summary>
	/// Inserts the jump instruction.
	/// </summary>
	/// <param name="context">The context.</param>
	/// <param name="destination">The destination.</param>
	public override void InsertJumpInstruction(Context context, BasicBlock destination)
	{
		context.AppendInstruction(ARM64.B, destination);
	}

	/// <summary>
	/// Determines whether [is instruction move] [the specified instruction].
	/// </summary>
	/// <param name="instruction">The instruction.</param>
	/// <returns></returns>
	public override bool IsInstructionMove(BaseInstruction instruction)
	{
		return instruction == ARM64.Mov32
			|| instruction == ARM64.Mov64
			|| instruction == ARM64.FMov32
			|| instruction == ARM64.FMov64;
	}

	/// <summary>
	/// Determines whether [is parameter store] [the specified context].
	/// </summary>
	/// <param name="node">The node.</param>
	/// <param name="operand">The operand.</param>
	/// <returns>
	///   <c>true</c> if [is parameter store] [the specified context]; otherwise, <c>false</c>.</returns>
	public override bool IsParameterStore(Node node, out Operand operand)
	{
		operand = null;

		if (node.ResultCount != 0
			|| node.OperandCount != 3
			|| !node.Instruction.IsMemoryWrite
			|| !node.Operand1.IsPhysicalRegister
			|| node.Operand1.Register != CPURegister.FP
			|| !node.Operand2.IsParameter)
			return false;

		operand = node.Operand2;
		return true;
	}

	/// <summary>
	/// Determines whether [is parameter load] [the specified context].
	/// </summary>
	/// <param name="node">The node.</param>
	/// <returns>
	///   <c>true</c> if [is parameter load] [the specified context]; otherwise, <c>false</c>.</returns>
	public override bool IsParameterLoad(Node node, out Operand operand)
	{
		operand = null;

		if (node.ResultCount != 1
			|| node.OperandCount != 2
			|| !node.Instruction.IsMemoryRead
			|| !node.Operand1.IsPhysicalRegister
			|| node.Operand1.Register != CPURegister.FP
			|| !node.Operand2.IsParameter)
			return false;

		operand = node.Operand2;
		return true;
	}

	public override bool IsConstantIntegerLoad(Node node, out Operand operand)
	{
		operand = null;

		if ((node.Instruction != ARM64.Mov32 && node.Instruction != ARM64.Mov64) || !node.Operand1.IsResolvedConstant)
			return false;

		operand = node.Operand1;
		return true;
	}
}
