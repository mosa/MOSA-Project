// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.RISCV64.Intrinsic;
using Mosa.Compiler.RISCV64.Transforms;

namespace Mosa.Compiler.RISCV64.Transforms.Stack;

public sealed class PrologueTransform : BaseRISCV64Transform
{
	public static readonly PrologueTransform Instance = new();
	private PrologueTransform() : base(IR.Prologue) { }

	public override bool Match(Context context, Transform transform) => transform.MethodCompiler.IsLocalStackFinalized;

	public override void Transform(Context context, Transform transform)
	{
		if (!transform.MethodCompiler.IsStackFrameRequired)
		{
			context.Empty();
			return;
		}

		var localSize = -(long)transform.MethodCompiler.StackSize;
		if (localSize < 0 || (localSize & 15) != 0)
			throw new CompilerException($"Invalid RISC-V stack frame size: {localSize}");
		// At entry, arguments begin at P. Set s0=P-16 so OffsetOfFirstParameter
		// (16) addresses P. The saved frame is 0(s0)=old s0 and 8(s0)=ra.
		// Local slots occupy negative offsets from s0, so reserve all localSize
		// bytes below the 16-byte header as well.
		var architecture = new Architecture();
		context.Empty();
		context.AppendInstruction(RISCV64.Addi, transform.StackPointer, transform.StackPointer, Operand.CreateConstant64(-16));
		context.AppendInstruction(RISCV64.Sd, null, transform.StackPointer, Operand.CreateConstant64(8), transform.LinkRegister);
		context.AppendInstruction(RISCV64.Sd, null, transform.StackPointer, Operand.Constant64_0, transform.StackFrame);
		context.AppendInstruction(RISCV64.Addi, transform.StackFrame, transform.StackPointer, Operand.Constant64_0);
		if (localSize != 0)
		{
			var adjustment = transform.PhysicalRegisters.Allocate64(transform.Architecture.IntegerScratchRegister);
			architecture.InsertMoveInstruction(context, adjustment, Operand.CreateConstant64((ulong)(-localSize)));
			context.AppendInstruction(RISCV64.Add, transform.StackPointer, transform.StackFrame, adjustment);
		}
	}
}

public sealed class EpilogueTransform : BaseRISCV64Transform
{
	public static readonly EpilogueTransform Instance = new();
	private EpilogueTransform() : base(IR.Epilogue) { }

	public override bool Match(Context context, Transform transform) => transform.MethodCompiler.IsLocalStackFinalized;

	public override void Transform(Context context, Transform transform)
	{
		context.Empty();
		if (transform.MethodCompiler.IsStackFrameRequired)
		{
			context.AppendInstruction(RISCV64.Addi, transform.StackPointer, transform.StackFrame, Operand.Constant64_0);
			context.AppendInstruction(RISCV64.Ld, transform.LinkRegister, transform.StackPointer, Operand.CreateConstant64(8));
			context.AppendInstruction(RISCV64.Ld, transform.StackFrame, transform.StackPointer, Operand.Constant64_0);
			context.AppendInstruction(RISCV64.Addi, transform.StackPointer, transform.StackPointer, Operand.Constant64_16);
		}
		context.AppendInstruction(RISCV64.Ret);
	}
}

public sealed class AddressOfTransform : BaseRISCV64Transform
{
	public static readonly AddressOfTransform Instance = new();
	private AddressOfTransform() : base(IR.AddressOf) { }

	public override bool Match(Context context, Transform transform) => context.Operand1.IsOnStack && transform.MethodCompiler.IsLocalStackFinalized;

	public override void Transform(Context context, Transform transform)
	{
		var operand = context.Operand1;
		if (!operand.IsResolvedConstant)
			throw new CompilerException($"Unresolved RISC-V stack address: {context}");
		var result = context.Result;
		var signed = RISCV64Instruction.SignedConstant(operand);
		if (signed is >= -2048 and <= 2047)
		{
			context.SetInstruction(RISCV64.Addi, result, transform.StackFrame, operand);
			context.Node.RetainStackSlot(operand);
			return;
		}

		if (result.IsPhysicalRegister && result.Register == CPURegister.T0)
			throw new CompilerException($"RISC-V stack address scratch conflict: {context}");
		var scratch = transform.PhysicalRegisters.Allocate64(CPURegister.T0);
		var before = context.InsertBefore();
		new Architecture().InsertMoveInstruction(before, scratch, Operand.CreateConstant64((ulong)signed));
		context.SetInstruction(RISCV64.Add, result, transform.StackFrame, scratch);
		context.Node.RetainStackSlot(operand);
	}
}

public sealed class ExceptionFuncletReturnTransform : BaseRISCV64Transform
{
	public static readonly ExceptionFuncletReturnTransform Instance = new();
	private ExceptionFuncletReturnTransform() : base(IR.ExceptionFuncletReturn) { }

	public override void Transform(Context context, Transform transform)
	{
		var resultOperand = context.Operand1;
		var contextOperand = context.Operand2;
		var contextPointer = transform.PhysicalRegisters.Allocate64(CPURegister.T3);
		var savedResult = transform.PhysicalRegisters.Allocate32(CPURegister.A1);
		var result = transform.PhysicalRegisters.Allocate32(CPURegister.A0);
		var zero = transform.PhysicalRegisters.Allocate64(CPURegister.Zero);

		context.Empty();
		new Architecture().InsertMoveInstruction(context, savedResult, resultOperand);
		context.AppendInstruction(RISCV64.Addiw, savedResult, savedResult, Operand.Constant64_0);
		context.AppendInstruction(RISCV64.Addi, contextPointer, contextOperand, Operand.Constant64_0);
		IntrinsicMethods.RestoreDispatcher(context, transform, contextPointer);
		context.AppendInstruction(RISCV64.Sltu, result, zero, savedResult);
		context.AppendInstruction(RISCV64.Ret);
		IntrinsicMethods.TerminateBlock(context);
	}
}

public static class StackTransforms
{
	public static readonly List<BaseTransform> List = new()
	{
		PrologueTransform.Instance,
		EpilogueTransform.Instance,
		AddressOfTransform.Instance,
		ExceptionFuncletReturnTransform.Instance,
	};
}
