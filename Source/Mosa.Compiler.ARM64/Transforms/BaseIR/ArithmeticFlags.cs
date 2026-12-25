// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public abstract class ArithmeticFlags : BaseIRTransform
{
	private readonly BaseInstruction instruction;
	private readonly ConditionCode condition;

	protected ArithmeticFlags(BaseInstruction ir, BaseInstruction instruction, ConditionCode condition) : base(ir, TransformType.Manual | TransformType.Transform)
	{
		this.instruction = instruction;
		this.condition = condition;
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var flag = context.Result2;
		var left = MoveConstantToRegister(transform, context, context.Operand1);
		var right = MoveConstantToRegisterOrImmediate(transform, context, context.Operand2);

		context.SetInstruction(instruction, InstructionOption.SetFlags, result, left, right);
		context.AppendInstruction(ARM64.CSet32, condition, flag);
	}
}

public sealed class AddCarryOut32 : ArithmeticFlags
{
	public static readonly AddCarryOut32 Instance = new();
	private AddCarryOut32() : base(IR.AddCarryOut32, ARM64.Add32, ConditionCode.Carry) { }
}

public sealed class AddCarryOut64 : ArithmeticFlags
{
	public static readonly AddCarryOut64 Instance = new();
	private AddCarryOut64() : base(IR.AddCarryOut64, ARM64.Add64, ConditionCode.Carry) { }
}

public sealed class AddOverflowOut32 : ArithmeticFlags
{
	public static readonly AddOverflowOut32 Instance = new();
	private AddOverflowOut32() : base(IR.AddOverflowOut32, ARM64.Add32, ConditionCode.Overflow) { }
}

public sealed class AddOverflowOut64 : ArithmeticFlags
{
	public static readonly AddOverflowOut64 Instance = new();
	private AddOverflowOut64() : base(IR.AddOverflowOut64, ARM64.Add64, ConditionCode.Overflow) { }
}

public sealed class SubCarryOut32 : ArithmeticFlags
{
	public static readonly SubCarryOut32 Instance = new();
	private SubCarryOut32() : base(IR.SubCarryOut32, ARM64.Sub32, ConditionCode.NoCarry) { }
}

public sealed class SubCarryOut64 : ArithmeticFlags
{
	public static readonly SubCarryOut64 Instance = new();
	private SubCarryOut64() : base(IR.SubCarryOut64, ARM64.Sub64, ConditionCode.NoCarry) { }
}

public sealed class SubOverflowOut32 : ArithmeticFlags
{
	public static readonly SubOverflowOut32 Instance = new();
	private SubOverflowOut32() : base(IR.SubOverflowOut32, ARM64.Sub32, ConditionCode.Overflow) { }
}

public sealed class SubOverflowOut64 : ArithmeticFlags
{
	public static readonly SubOverflowOut64 Instance = new();
	private SubOverflowOut64() : base(IR.SubOverflowOut64, ARM64.Sub64, ConditionCode.Overflow) { }
}
