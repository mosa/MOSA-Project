// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.Stack;

/// <summary>
/// ConvertR4ToI64
/// </summary>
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
			return;

		var stackSize = transform.MethodCompiler.StackSize;
		if (stackSize > 0)
			throw new CompilerException($"Invalid ARM32 stack frame size: {stackSize}");

		var registerList = Operand.CreateConstant32((1u << (int)transform.StackFrame.Register.RegisterCode) | (1u << (int)transform.Architecture.LinkRegister.RegisterCode));

		context.SetInstruction(ARM32.Push, null, registerList);
		context.AppendInstruction(ARM32.Mov, transform.StackFrame, transform.StackPointer);

		var remaining = (uint)-(long)stackSize;
		for (var shift = 0; shift < 32; shift += 8)
		{
			var chunk = remaining & (0xFFu << shift);
			if (chunk == 0)
				continue;

			if (!ARMHelper.CalculateRotatedImmediateValue(chunk, out var immediate, out _, out _))
				throw new CompilerException($"Cannot encode ARM32 stack adjustment: {chunk}");

			context.AppendInstruction(ARM32.Sub, transform.StackPointer, transform.StackPointer, Operand.CreateConstant32(immediate));
		}
	}
}
