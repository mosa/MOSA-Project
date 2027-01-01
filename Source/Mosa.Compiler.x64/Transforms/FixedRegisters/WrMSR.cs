// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x64.Transforms.FixedRegisters;

/// <summary>
/// WrMSR
/// </summary>
public sealed class WrMSR : BaseTransform
{
	public static readonly WrMSR Instance = new();

	private WrMSR() : base(X64.WrMSR, TransformType.Manual | TransformType.Transform)
	{
	}

	public override bool Match(Context context, Transform transform)
	{
		return !(context.Operand1.IsPhysicalRegister
				 && context.Operand2.IsPhysicalRegister
				 && context.Operand3.IsPhysicalRegister
				 && context.Operand1.Register == CPURegister.RCX
				 && context.Operand2.Register == CPURegister.RAX
				 && context.Operand3.Register == CPURegister.RDX);
	}

	public override void Transform(Context context, Transform transform)
	{
		var index = context.Operand1;
		var low = context.Operand2;
		var high = context.Operand3;

		var rcx = transform.PhysicalRegisters.Allocate64(CPURegister.RCX);
		var rax = transform.PhysicalRegisters.Allocate64(CPURegister.RAX);
		var rdx = transform.PhysicalRegisters.Allocate64(CPURegister.RDX);

		context.SetInstruction(X64.Mov64, rcx, index);
		context.AppendInstruction(X64.Mov64, rax, low);
		context.AppendInstruction(X64.Mov64, rdx, high);
		context.AppendInstruction(X64.WrMSR, null, rcx, rax, rdx);
	}
}
