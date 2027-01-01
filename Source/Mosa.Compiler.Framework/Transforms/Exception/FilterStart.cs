// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common.Exceptions;

namespace Mosa.Compiler.Framework.Transforms.Exception;

/// <summary>
/// Initializes an exception filter with the active exception object.
/// </summary>
public sealed class FilterStart : BaseExceptionTransform
{
	public static readonly FilterStart Instance = new();

	private FilterStart() : base(IR.FilterStart, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		transform.BasicBlocks.RemoveHeaderBlock(context.Block);

		var exceptionVirtualRegister = context.Result;
		var clauseIndex = context.Block.ExceptionFilterClauseIndex;
		if (clauseIndex < 0 || !context.Block.ExceptionFilterOwnershipKnown)
			throw new CompilerException($"Missing exception filter ownership in {transform.Method.FullName}");

		var handler = transform.Method.ExceptionHandlers[clauseIndex];
		var funclet = new ExceptionFuncletRegion(clauseIndex, context.Node, handler.FilterStart.Value, handler.HandlerStart);

		foreach (var block in transform.BasicBlocks)
		{
			if (block.ExceptionFilterClauseIndex == clauseIndex)
				funclet.OwnedBlocks.Add(block);
		}

		transform.MethodCompiler.MethodData.ExceptionFuncletRegions.Add(funclet);

		context.SetInstruction(IR.KillAll);
		context.AppendInstruction(IR.Gen, transform.ExceptionRegister);
		context.AppendInstruction(IR.MoveObject, exceptionVirtualRegister, transform.ExceptionRegister);
		SaveLinkRegister(context, transform, false);
	}
}
