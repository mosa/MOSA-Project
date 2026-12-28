// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Transforms.FixedRegisters;

/// <summary>
/// In8
/// </summary>
public sealed class In8 : BaseTransform
{
	public static readonly In8 Instance = new();

	private In8() : base(X86.In8, TransformType.Manual | TransformType.Transform)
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
			context.SetInstruction(X86.In8, eax, operand1);
		}
		else
		{
			var edx = transform.PhysicalRegisters.Allocate32(CPURegister.EDX);
			context.SetInstruction(X86.Mov32, edx, operand1);
			context.AppendInstruction(X86.In8, eax, edx);
		}

		context.AppendInstruction(X86.Mov32, result, eax);
	}
}
