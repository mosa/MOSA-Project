// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;

namespace Mosa.Compiler.Framework.Transforms.Conversion
{
	public abstract class BaseConversionTransform : BaseTransform
	{
		public BaseConversionTransform(BaseInstruction instruction, TransformType type, int priority = -10, bool log = false)
			: base(instruction, type, priority, log)
		{ }

		public override bool Match(Context context, Transform transform)
		{
			return true;
		}

		public void CallConversion(Transform transform, Context context, string vmcall)
		{
			var result = context.Result;
			var source = context.Operand1;

			var method = transform.GetMethod("Mosa.Runtime.Math.Conversion", vmcall);

			Debug.Assert(method != null);

			var symbol = Operand.CreateLabel(method, transform.Is32BitPlatform);

			context.SetInstruction(IR.CallStatic, result, symbol, source);

			transform.MethodScanner.MethodInvoked(method, transform.Method);
		}
	}
}
