// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Stages;

namespace Mosa.Compiler.Framework.Transforms.Exception;

/// <summary>
/// Throw
/// </summary>
public sealed class Throw : BaseExceptionTransform
{
	public static readonly Throw Instance = new();

	private Throw() : base(IR.Throw, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var method = transform.GetManager<ExceptionManager>().RequireExceptionHandler(transform.Compiler);

		context.SetInstruction(IR.MoveObject, transform.ExceptionRegister, context.Operand1);
		context.AppendInstruction(IR.CallStatic, null, Operand.CreateLabel(method, transform.Is32BitPlatform));

		transform.MethodScanner.MethodInvoked(method, transform.Method);
	}
}
