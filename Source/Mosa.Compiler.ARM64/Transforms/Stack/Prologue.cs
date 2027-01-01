// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;
using Mosa.Compiler.ARM64.Transforms;

namespace Mosa.Compiler.ARM64.Transforms.Stack;

public sealed class Prologue : BaseTransform
{
	public static readonly Prologue Instance = new();

	private Prologue() : base(IR.Prologue, TransformType.Manual | TransformType.Transform)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		return transform.MethodCompiler.IsLocalStackFinalized;
	}

	public override void Transform(Context context, Transform transform)
	{
		if (!transform.MethodCompiler.IsStackFrameRequired)
		{
			context.Empty();
			return;
		}

		var stackSize = transform.MethodCompiler.StackSize;
		if (stackSize > 0 || (stackSize & 15) != 0)
			throw new CompilerException($"Invalid ARM64 stack frame size: {stackSize}");

		context.SetInstruction(ARM64.Sub64, transform.StackPointer, transform.StackPointer, Operand.CreateConstant64(16));
		context.AppendInstruction(ARM64.Stp64, null, transform.StackPointer, Operand.Constant64_0, transform.StackFrame, transform.LinkRegister);
		context.AppendInstruction(ARM64.Add64, transform.StackFrame, transform.StackPointer, Operand.Constant64_0);

		if (stackSize != 0)
		{
			var adjustment = transform.PhysicalRegisters.Allocate64(transform.Architecture.IntegerScratchRegister);
			var bits = (ulong)(-(long)stackSize);
			context.AppendInstruction(ARM64.Movw64, adjustment, Operand.CreateConstant32((uint)(bits & 0xFFFF)));
			if (((bits >> 16) & 0xFFFF) != 0)
				context.AppendInstruction(ARM64.Movt64, adjustment, adjustment, Operand.CreateConstant32((uint)((bits >> 16) & 0xFFFF)));
			if (((bits >> 32) & 0xFFFF) != 0)
				context.AppendInstruction(ARM64.Movt64Lsl32, adjustment, adjustment, Operand.CreateConstant32((uint)((bits >> 32) & 0xFFFF)));
			if (((bits >> 48) & 0xFFFF) != 0)
				context.AppendInstruction(ARM64.Movt64Lsl48, adjustment, adjustment, Operand.CreateConstant32((uint)(bits >> 48)));
			context.AppendInstruction(ARM64.SubExtended64, transform.StackPointer, transform.StackPointer, adjustment);
		}
	}
}
