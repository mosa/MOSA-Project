// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.BaseIR
{
	public abstract class BaseIRTransform : BaseX64Transform
	{
		public BaseIRTransform(BaseInstruction instruction, TransformType type, bool log = false)
			: base(instruction, type, log)
		{ }

		#region Overrides

		public override bool Match(Context context, Transform transform)
		{
			return true;
		}

		#endregion Overrides

		#region Helpers

		protected static void ExtendInteger(Context context, Transform transform, BaseInstruction instruction)
		{
			var operand = context.Operand1;
			if (operand.IsConstant)
			{
				var register = transform.VirtualRegisters.Allocate32();
				context.InsertBefore().SetInstruction(X64.Mov32, register, operand);
				operand = register;
			}

			context.SetInstruction(instruction, context.Result, operand);
		}

		#endregion Helpers
	}
}
