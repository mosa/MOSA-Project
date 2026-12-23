// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Runtime.Intrinsic::SuppressStackFrame")]
	private static void SuppressStackFrame(Context context, Transform transform)
	{
		transform.MethodCompiler.IsStackFrameRequired = false;
		context.Empty();
	}
}
