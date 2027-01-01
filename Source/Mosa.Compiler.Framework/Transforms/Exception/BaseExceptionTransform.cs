// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.MosaTypeSystem;

namespace Mosa.Compiler.Framework.Transforms.Exception;

public abstract class BaseExceptionTransform : BaseTransform
{
	public BaseExceptionTransform(BaseInstruction instruction, TransformType type, bool log = false)
		: base(instruction, type, log)
	{ }

	#region Overrides

	public override bool Match(Context context, Transform transform)
	{
		return true;
	}

	#endregion Overrides

	#region Helpers

	public MosaExceptionHandler FindImmediateExceptionHandler(Transform transform, int label)
	{
		foreach (var handler in transform.Method.ExceptionHandlers)
		{
			if (handler.IsLabelWithinTry(label) || handler.IsLabelWithinHandler(label)
				|| handler.FilterStart.HasValue && label >= handler.FilterStart.Value && label < handler.HandlerStart)
			{
				return handler;
			}
		}

		return null;
	}

	public MosaExceptionHandler FindNextEnclosingFinallyHandler(Transform transform, MosaExceptionHandler exceptionHandler)
	{
		var index = transform.Method.ExceptionHandlers.IndexOf(exceptionHandler);
		var at = exceptionHandler.TryStart;

		for (var i = index + 1; i < transform.Method.ExceptionHandlers.Count; i++)
		{
			var entry = transform.Method.ExceptionHandlers[i];

			if (entry.ExceptionHandlerType != ExceptionHandlerType.Finally
				|| !entry.IsLabelWithinTry(at))
				continue;

			return entry;
		}

		return null;
	}

	public static BasicBlock TraverseBackToNativeBlock(BasicBlock block)
	{
		var start = block;

		while (start.IsCompilerBlock)
		{
			if (!start.HasPreviousBlocks)
				return null;

			start = start.PreviousBlocks[0]; // any one
		}

		return start;
	}

	protected static void SaveLinkRegister(Context context, Transform transform, bool cleanupOnly)
	{
		if (transform.LinkRegister == null)
			return;

		var dispatchSlot = transform.MethodCompiler.ExceptionDispatchContext;
		var dispatchContext = transform.VirtualRegisters.AllocateManagedPointer();
		var pointerSize = transform.NativePointerSize;
		var savedLinkOffset = checked((int)(pointerSize * 10 + 16));

		context.AppendInstruction(IR.LoadManagedPointer, dispatchContext, transform.StackFrame, dispatchSlot);

		if (!cleanupOnly)
		{
			context.AppendInstruction(IR.Gen, transform.LinkRegister);
			context.AppendInstruction(IR.StoreManagedPointer, null, dispatchContext,
				Operand.CreateConstant32((int)savedLinkOffset), transform.LinkRegister);
			return;
		}

		var continuation = transform.Split(context);
		var blocks = transform.CreateNewBlockContexts(2, context.Label);
		var checkPhase = blocks[0];
		var saveLink = blocks[1];
		var phase = transform.VirtualRegisters.Allocate32();
		var phaseOffset = pointerSize * 8 + 8;

		context.AppendInstruction(transform.BranchInstruction, ConditionCode.Equal, null,
			dispatchContext, transform.ConstantZero, continuation.Block);
		context.AppendInstruction(IR.Jmp, checkPhase.Block);

		checkPhase.AppendInstruction(IR.Load32, phase, dispatchContext, Operand.CreateConstant32((int)phaseOffset));
		checkPhase.AppendInstruction(IR.And32, phase, phase, Operand.CreateConstant32(4));
		checkPhase.AppendInstruction(transform.BranchInstruction, ConditionCode.Equal, null,
			phase, Operand.Constant32_0, continuation.Block);
		checkPhase.AppendInstruction(IR.Jmp, saveLink.Block);

		saveLink.AppendInstruction(IR.Gen, transform.LinkRegister);
		saveLink.AppendInstruction(IR.StoreManagedPointer, null, dispatchContext,
			Operand.CreateConstant32((int)savedLinkOffset), transform.LinkRegister);
		saveLink.AppendInstruction(IR.Jmp, continuation.Block);
	}

	#endregion Helpers
}
