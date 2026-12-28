// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Stages;

/// <summary>
/// Calculates the layout of the stack of the method.
/// </summary>
public sealed class StackLayoutStage : BaseMethodCompilerStage
{
	protected override void Run()
	{
		if (HasPlatformInstructions)
			return;

		// Layout stack variables
		var size = MethodCompiler.IsStackFrameRequired ? LayoutVariables(MethodCompiler.LocalStack, Architecture.OffsetOfFirstLocal) : 0;

		MethodCompiler.StackSize = size;
		MethodData.LocalMethodStackSize = -size;
		MethodCompiler.IsLocalStackFinalized = true;

		if (MethodCompiler.ExceptionDispatchContext != null && BasicBlocks.PrologueBlock != null)
		{
			var context = BasicBlocks.PrologueBlock.ContextBeforeBranch;
			Architecture.InsertZeroStackReference(context, MethodCompiler.StackFrame, checked((int)MethodCompiler.ExceptionDispatchContext.Offset));
			Architecture.InsertZeroStackReference(context, MethodCompiler.StackFrame, checked((int)MethodCompiler.ExceptionDispatchObject.Offset));
		}

		TraceStackLocals();
	}

	#region Internals

	private void TraceStackLocals()
	{
		var trace = CreateTraceLog("Stack Local", 5);

		if (trace == null)
			return;

		foreach (var local in MethodCompiler.LocalStack)
		{
			if (!local.IsUsed)
				continue;

			trace.Log($"{local}: offset = {local.Offset}");
		}
	}

	/// <summary>
	/// Performs a stack layout of all local variables in the list.
	/// </summary>
	/// <param name="localStack">The enumerable holding all locals.</param>
	/// <param name="offsetOfFirst">The offset of first.</param>
	///
	/// <returns></returns>
	private int LayoutVariables(LocalStack localStack, int offsetOfFirst)
	{
		var offset = offsetOfFirst;

		if (MethodCompiler.ExceptionDispatchContext != null)
		{
			offset -= (int)Architecture.NativePointerSize;
			MethodCompiler.ExceptionDispatchContext.Offset = offset;
			MethodCompiler.ExceptionDispatchContext.IsResolved = true;
			MethodData.ExceptionDispatchContextOffset = offset;

			offset -= (int)Architecture.NativePointerSize;
			MethodCompiler.ExceptionDispatchObject.Offset = offset;
			MethodCompiler.ExceptionDispatchObject.IsResolved = true;
			MethodData.ExceptionDispatchObjectOffset = offset;
		}

		foreach (var local in localStack)
		{
			if (!local.IsUsed || local == MethodCompiler.ExceptionDispatchContext || local == MethodCompiler.ExceptionDispatchObject)
				continue;

			var size = MethodCompiler.GetSize(local, true);

			offset -= (int)size;

			local.Offset = offset;
			local.IsResolved = true;

			if (local.Low != null)
			{
				local.Low.Offset = offset;
				local.Low.IsResolved = true;
			}
			if (local.High != null)
			{
				local.High.Offset = offset + 4;
				local.High.IsResolved = true;
			}
		}

		return offset;
	}

	#endregion Internals
}
