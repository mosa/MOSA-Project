// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.Transforms.Call;

namespace Mosa.Compiler.ARM32.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.ARM32.Intrinsic::UnitTestCall")]
	private static void UnitTestCall(Context context, Transform transform)
	{
		var result = context.Result;
		var operands = context.GetOperands();
		var target = operands[0];
		operands.RemoveAt(0);
		context.Empty();
		BasePlugTransform.MakeCall(transform, context, target, result, operands);
	}
}
