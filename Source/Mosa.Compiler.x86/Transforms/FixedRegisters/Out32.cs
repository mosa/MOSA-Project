// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Transforms.FixedRegisters;

/// <summary>
/// Out32
/// </summary>
public sealed class Out32 : BaseTransform
{
	public static readonly Out32 Instance = new();

	private Out32() : base(X86.Out32, TransformType.Manual | TransformType.Transform)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		if (PortOperand.IsEncodable(context.Operand1)
			&& context.Operand2.IsPhysicalRegister
			&& context.Operand2.Register == CPURegister.EAX)
			return false;

		return true;
	}

	public override void Transform(Context context, Transform transform)
	{
		var operand1 = context.Operand1;
		var operand2 = context.Operand2;

		var eax = transform.PhysicalRegisters.Allocate32(CPURegister.EAX);

		if (PortOperand.IsImmediate(operand1))
		{
			context.SetInstruction(X86.Mov32, eax, operand2);
			context.AppendInstruction(X86.Out32, null, operand1, eax);
		}
		else
		{
			var edx = transform.PhysicalRegisters.Allocate32(CPURegister.EDX);
			context.SetInstruction(X86.Mov32, edx, operand1);
			context.AppendInstruction(X86.Mov32, eax, operand2);
			context.AppendInstruction(X86.Out32, null, edx, eax);
		}
	}
}
