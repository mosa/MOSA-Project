// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.BaseIR;

/// <summary>
/// Store64
/// </summary>
public sealed class Store64 : BaseIRTransform
{
	public static readonly Store64 Instance = new();

	private Store64() : base(IR.Store64, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		transform.SplitOperand(context.Operand1, out var address, out _);
		transform.SplitOperand(context.Operand2, out var offset, out _);
		transform.SplitOperand(context.Operand3, out var valueLow, out var valueHigh);

		address = MoveConstantToRegister(transform, context, address);
		offset = MoveConstantToRegisterOrImmediate(transform, context, offset);
		valueLow = MoveConstantToRegister(transform, context, valueLow);
		valueHigh = MoveConstantToRegister(transform, context, valueHigh);

		var lowAddress = transform.VirtualRegisters.Allocate32();
		var highAddress = transform.VirtualRegisters.Allocate32();

		context.SetInstruction(ARM32.Add, lowAddress, address, offset);
		context.AppendInstruction(ARM32.Str32, null, lowAddress, Operand.Constant32_0, valueLow);
		context.AppendInstruction(ARM32.Add, highAddress, lowAddress, Operand.Constant32_4);
		context.AppendInstruction(ARM32.Str32, null, highAddress, Operand.Constant32_0, valueHigh);
	}
}
