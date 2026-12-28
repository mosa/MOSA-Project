// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.x64.Intrinsic;
using Mosa.Runtime;

namespace Mosa.Compiler.x64.Transforms.Stack;

/// <summary>
/// Restores the dispatcher frame and returns from an exception funclet.
/// </summary>
public sealed class ExceptionFuncletReturn : BaseTransform
{
	public static readonly ExceptionFuncletReturn Instance = new();

	private ExceptionFuncletReturn() : base(IR.ExceptionFuncletReturn, TransformType.Manual | TransformType.Transform)
	{
	}

	public override bool Match(Context context, Transform transform) => true;

	public override void Transform(Context context, Transform transform)
	{
		var resultOperand = context.Operand1;
		var contextOperand = context.Operand2;
		var result = transform.PhysicalRegisters.Allocate32(CPURegister.RAX);
		var savedResult = transform.PhysicalRegisters.Allocate32(CPURegister.RBX);
		var contextPointer = transform.PhysicalRegisters.Allocate64(CPURegister.R10);
		var value = transform.PhysicalRegisters.Allocate64(CPURegister.R12);
		var slotAddress = transform.PhysicalRegisters.Allocate64(CPURegister.R11);
		var offset = transform.PhysicalRegisters.Allocate64(CPURegister.R13);
		var offset32 = transform.PhysicalRegisters.Allocate32(CPURegister.R13);
		var stackPointer = transform.StackPointer;
		var stackFrame = transform.StackFrame;

		context.SetInstruction(X64.Mov32, savedResult, resultOperand);
		context.AppendInstruction(X64.Mov64, contextPointer, contextOperand);
		context.AppendInstruction(X64.MovLoad64, transform.ExceptionRegister, contextPointer, Operand.CreateConstant64(ExceptionDispatchLayout.SavedExceptionOffset(8)));
		context.AppendInstruction(X64.MovLoad64, value, contextPointer, Operand.CreateConstant64(ExceptionDispatchLayout.ProtectedFrameOffset(8)));
		context.AppendInstruction(X64.MovLoad32, offset32, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.ContextSlotOffset(8)));
		context.AppendInstruction(X64.Movsx32To64, offset, offset32);
		context.AppendInstruction(X64.Mov64, slotAddress, value);
		context.AppendInstruction(X64.Add64, slotAddress, slotAddress, offset);
		context.AppendInstruction(X64.MovLoad64, value, contextPointer, Operand.CreateConstant64(ExceptionDispatchLayout.PreviousContextOffset(8)));
		context.AppendInstruction(X64.MovStore64, null, slotAddress, Operand.Constant64_0, value);
		context.AppendInstruction(X64.MovLoad64, value, contextPointer, Operand.CreateConstant64(ExceptionDispatchLayout.ProtectedFrameOffset(8)));
		context.AppendInstruction(X64.MovLoad32, offset32, contextPointer, Operand.CreateConstant32(ExceptionDispatchLayout.ObjectSlotOffset(8)));
		context.AppendInstruction(X64.Movsx32To64, offset, offset32);
		context.AppendInstruction(X64.Mov64, slotAddress, value);
		context.AppendInstruction(X64.Add64, slotAddress, slotAddress, offset);
		context.AppendInstruction(X64.MovLoad64, value, contextPointer, Operand.CreateConstant64(ExceptionDispatchLayout.PreviousObjectOffset(8)));
		context.AppendInstruction(X64.MovStore64, null, slotAddress, Operand.Constant64_0, value);
		context.AppendInstruction(X64.MovLoad64, transform.LeaveTargetRegister, contextPointer, Operand.CreateConstant64(ExceptionDispatchLayout.SavedLeaveTargetOffset(8)));
		context.AppendInstruction(X64.MovLoad64, stackFrame, contextPointer, Operand.CreateConstant64(ExceptionDispatchLayout.FramePointerOffset(8)));
		context.AppendInstruction(X64.MovLoad64, stackPointer, contextPointer, Operand.Constant64_0);
		context.AppendInstruction(X64.Sub64, stackPointer, stackPointer, Operand.CreateConstant64(8));
		context.AppendInstruction(X64.Cmp32, null, savedResult, Operand.Constant32_0);
		context.AppendInstruction(X64.Setcc, ConditionCode.NotEqual, result);
		context.AppendInstruction(X64.Movzx8To32, result, result);
		context.AppendInstruction(X64.Ret);

		IntrinsicMethods.TerminateBlock(context);
	}
}
