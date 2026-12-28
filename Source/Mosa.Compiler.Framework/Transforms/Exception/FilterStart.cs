// Copyright (c) MOSA Project. Licensed under the New BSD License.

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
		var handler = FindImmediateExceptionHandler(transform, context.Block.Label);
		var clauseIndex = transform.Method.ExceptionHandlers.IndexOf(handler);
		transform.MethodCompiler.MethodData.ExceptionFuncletRegions.Add(new ExceptionFuncletRegion(clauseIndex, context.Block));

		context.SetInstruction(IR.KillAll);
		context.AppendInstruction(IR.Gen, transform.ExceptionRegister);
		context.AppendInstruction(IR.MoveObject, exceptionVirtualRegister, transform.ExceptionRegister);
		SaveLinkRegister(context, transform, false);
	}
}
