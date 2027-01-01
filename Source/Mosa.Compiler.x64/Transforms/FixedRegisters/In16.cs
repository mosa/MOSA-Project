// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.FixedRegisters;

/// <summary>
/// In16
/// </summary>
public sealed class In16 : BaseTransform
{
	public static readonly In16 Instance = new();

	private In16() : base(X64.In16, TransformType.Manual | TransformType.Transform)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		return !(context.Result.IsPhysicalRegister
				 && context.Result.Register == CPURegister.RAX
				 && PortOperand.IsEncodable(context.Operand1));
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var operand1 = context.Operand1;

		var rax = transform.PhysicalRegisters.Allocate32(CPURegister.RAX);

		if (PortOperand.IsImmediate(operand1))
		{
			context.SetInstruction(X64.In16, rax, operand1);
		}
		else
		{
			var rdx = transform.PhysicalRegisters.Allocate32(CPURegister.RDX);
			context.SetInstruction(X64.Mov32, rdx, operand1);
			context.AppendInstruction(X64.In16, rax, rdx);
		}

		context.AppendInstruction(X64.Movzx16To32, result, rax);
	}
}
