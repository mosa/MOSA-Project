// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Transforms.FixedRegisters;

/// <summary>
/// In16
/// </summary>
public sealed class In16 : BaseTransform
{
	public static readonly In16 Instance = new();

	private In16() : base(X86.In16, TransformType.Manual | TransformType.Transform)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		if (context.Result.IsPhysicalRegister
			&& context.Result.Register == CPURegister.EAX
			&& PortOperand.IsEncodable(context.Operand1))
			return false;

		return true;
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var operand1 = context.Operand1;

		var eax = transform.PhysicalRegisters.Allocate32(CPURegister.EAX);

		if (PortOperand.IsImmediate(operand1))
		{
			context.SetInstruction(X86.In16, eax, operand1);
		}
		else
		{
			var edx = transform.PhysicalRegisters.Allocate32(CPURegister.EDX);
			context.SetInstruction(X86.Mov32, edx, operand1);
			context.AppendInstruction(X86.In16, eax, edx);
		}

		context.AppendInstruction(X86.Mov32, result, eax);
	}
}
