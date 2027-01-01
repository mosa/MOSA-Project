// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Intrinsic;

internal static partial class IntrinsicMethods
{
	[IntrinsicMethod("Mosa.Compiler.x86.Intrinsic::CmpXChgLoad64")]
	private static void CmpXChgLoad64(Context context, Transform transform)
	{
		var location = context.Operand1;
		var value = context.Operand2;
		var comparand = context.Operand3;
		var result = context.Result;

		var valueLow = transform.VirtualRegisters.Allocate32();
		var valueHigh = transform.VirtualRegisters.Allocate32();
		var comparandLow = transform.VirtualRegisters.Allocate32();
		var comparandHigh = transform.VirtualRegisters.Allocate32();
		var eax = transform.PhysicalRegisters.Allocate32(CPURegister.EAX);
		var edx = transform.PhysicalRegisters.Allocate32(CPURegister.EDX);
		var ebx = transform.PhysicalRegisters.Allocate32(CPURegister.EBX);
		var ecx = transform.PhysicalRegisters.Allocate32(CPURegister.ECX);

		context.SetInstruction(IR.GetLow32, valueLow, value);
		context.AppendInstruction(IR.GetHigh32, valueHigh, value);
		context.AppendInstruction(IR.GetLow32, comparandLow, comparand);
		context.AppendInstruction(IR.GetHigh32, comparandHigh, comparand);
		context.AppendInstruction(X86.Mov32, eax, comparandLow);
		context.AppendInstruction(X86.Mov32, edx, comparandHigh);
		context.AppendInstruction(X86.Mov32, ebx, valueLow);
		context.AppendInstruction(X86.Mov32, ecx, valueHigh);
		context.AppendInstruction2(X86.CmpXChgLoad64, eax, edx, location, eax, edx);
		context.AppendOperands([ebx, ecx]);
		context.AppendInstruction(IR.To64, result, eax, edx);
	}
}
