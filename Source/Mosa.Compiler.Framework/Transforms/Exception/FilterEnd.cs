// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;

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
		var clauseIndex = context.Block.ExceptionFilterClauseIndex;
		if (clauseIndex < 0 || !context.Block.ExceptionFilterOwnershipKnown)
			throw new CompilerException($"Missing exception filter return ownership in {transform.Method.FullName}");

		var funclet = transform.MethodCompiler.MethodData.ExceptionFuncletRegions.Find(region => region.ClauseIndex == clauseIndex);
		if (funclet == null)
			throw new CompilerException($"Missing exception filter region in {transform.Method.FullName}");

		funclet.OwnedBlocks.Add(context.Block);
		context.Block.ExceptionFilterClauseIndex = clauseIndex;
		context.Block.ExceptionFilterOwnershipKnown = true;

		context.SetInstruction(IR.LoadManagedPointer, dispatchContext, transform.StackFrame, slot);
		context.AppendInstruction(IR.ExceptionFuncletReturn, null, result, dispatchContext);
		funclet.ReturnInstructions.Add(context.Node);
	}
}
