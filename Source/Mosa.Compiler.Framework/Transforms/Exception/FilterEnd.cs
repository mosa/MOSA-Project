// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.Framework.Transforms.Exception;

/// <summary>
/// Returns an exception filter result to its dispatcher.
/// </summary>
public sealed class FilterEnd : BaseExceptionTransform
{
	public static readonly FilterEnd Instance = new();

	private FilterEnd() : base(IR.FilterEnd, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Operand1;
		var dispatchContext = transform.VirtualRegisters.AllocateManagedPointer();
		var slot = transform.MethodCompiler.ExceptionDispatchContext;
		var naturalBlock = TraverseBackToNativeBlock(context.Block);
		var handler = FindImmediateExceptionHandler(transform, naturalBlock.Label);
		var clauseIndex = transform.Method.ExceptionHandlers.IndexOf(handler);
		var funclet = transform.MethodCompiler.MethodData.ExceptionFuncletRegions.Find(region => region.ClauseIndex == clauseIndex);

		if (funclet != null)
			funclet.ReturnBlocks.Add(context.Block);

		context.SetInstruction(IR.LoadManagedPointer, dispatchContext, transform.StackFrame, slot);
		context.AppendInstruction(IR.ExceptionFuncletReturn, null, result, dispatchContext);
	}
}
