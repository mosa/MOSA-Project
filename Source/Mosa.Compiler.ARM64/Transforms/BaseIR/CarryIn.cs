// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public abstract class CarryIn : BaseIRTransform
{
	private readonly BaseInstruction instruction;

	private protected CarryIn(BaseInstruction ir, BaseInstruction instruction)
		: base(ir, TransformType.Manual | TransformType.Transform)
	{
		this.instruction = instruction;
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var operand1 = MoveConstantToRegister(transform, context, context.Operand1);
		var operand2 = MoveConstantToRegister(transform, context, context.Operand2);
		var carry = MoveConstantToRegister(transform, context, context.Operand3);
		var intermediate = transform.VirtualRegisters.Allocate(result);

		context.SetInstruction(instruction, intermediate, operand1, operand2);
		context.AppendInstruction(instruction, result, intermediate, carry);
	}
}

public sealed class AddCarryIn32 : CarryIn
{
	public static readonly AddCarryIn32 Instance = new();
	private AddCarryIn32() : base(IR.AddCarryIn32, ARM64.Add32) { }
}

public sealed class AddCarryIn64 : CarryIn
{
	public static readonly AddCarryIn64 Instance = new();
	private AddCarryIn64() : base(IR.AddCarryIn64, ARM64.Add64) { }
}

public sealed class SubCarryIn32 : CarryIn
{
	public static readonly SubCarryIn32 Instance = new();
	private SubCarryIn32() : base(IR.SubCarryIn32, ARM64.Sub32) { }
}

public sealed class SubCarryIn64 : CarryIn
{
	public static readonly SubCarryIn64 Instance = new();
	private SubCarryIn64() : base(IR.SubCarryIn64, ARM64.Sub64) { }
}
