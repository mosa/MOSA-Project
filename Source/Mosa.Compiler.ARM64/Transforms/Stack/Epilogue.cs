// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.Stack;

public sealed class Epilogue : BaseTransform
{
	public static readonly Epilogue Instance = new();

	private Epilogue() : base(IR.Epilogue, TransformType.Manual | TransformType.Transform)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		return transform.MethodCompiler.IsLocalStackFinalized;
	}

	public override void Transform(Context context, Transform transform)
	{
		context.Empty();
		if (!transform.MethodCompiler.IsStackFrameRequired)
		{
			context.AppendInstruction(ARM64.Ret);
			return;
		}

		var stackSize = transform.MethodCompiler.StackSize;
		if (stackSize > 0 || (stackSize & 15) != 0)
			throw new CompilerException($"Invalid ARM64 stack frame size: {stackSize}");

		context.AppendInstruction(ARM64.Add64, transform.StackPointer, transform.StackFrame, Operand.CreateConstant64(-(long)stackSize));
		context.AppendInstruction2(ARM64.Ldp64, transform.StackFrame, transform.LinkRegister, transform.StackPointer, Operand.Constant64_0);
		context.AppendInstruction(ARM64.Add64, transform.StackPointer, transform.StackPointer, Operand.CreateConstant64(16));
		context.AppendInstruction(ARM64.Ret);
	}
}
