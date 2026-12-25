// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public abstract class MultiplyFlags : BaseIRTransform
{
	private readonly bool wide;
	private readonly bool signed;

	protected MultiplyFlags(BaseInstruction ir, bool wide, bool signed) : base(ir, TransformType.Manual | TransformType.Transform)
	{
		this.wide = wide;
		this.signed = signed;
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var flag = context.Result2;
		var left = MoveConstantToRegister(transform, context, context.Operand1);
		var right = MoveConstantToRegister(transform, context, context.Operand2);
		var high = transform.VirtualRegisters.Allocate64();
		var expected = transform.VirtualRegisters.Allocate64();

		if (wide)
		{
			context.SetInstruction(signed ? ARM64.Smulh : ARM64.Umulh, high, left, right);
			context.AppendInstruction(ARM64.Mul64, result, left, right);
			if (signed)
				context.AppendInstruction(ARM64.Asr64, expected, result, Operand.CreateConstant32(63));
			else
				context.AppendInstruction(ARM64.Movw64, expected, Operand.Constant32_0);
		}
		else
		{
			var product = transform.VirtualRegisters.Allocate64();

			context.SetInstruction(signed ? ARM64.Smull32 : ARM64.Umull32, product, left, right);
			context.AppendInstruction(ARM64.Mov32, result, product);
			context.AppendInstruction(signed ? ARM64.Sxtw64 : ARM64.Mov32, expected, result);
			context.AppendInstruction(ARM64.Mov64, high, product);
		}

		context.AppendInstruction(ARM64.Cmp64, null, high, expected);
		context.AppendInstruction(ARM64.CSet32, ConditionCode.NotEqual, flag);
	}
}

public sealed class MulCarryOut32 : MultiplyFlags
{
	public static readonly MulCarryOut32 Instance = new();
	private MulCarryOut32() : base(IR.MulCarryOut32, false, false) { }
}

public sealed class MulCarryOut64 : MultiplyFlags
{
	public static readonly MulCarryOut64 Instance = new();
	private MulCarryOut64() : base(IR.MulCarryOut64, true, false) { }
}

public sealed class MulOverflowOut32 : MultiplyFlags
{
	public static readonly MulOverflowOut32 Instance = new();
	private MulOverflowOut32() : base(IR.MulOverflowOut32, false, true) { }
}

public sealed class MulOverflowOut64 : MultiplyFlags
{
	public static readonly MulOverflowOut64 Instance = new();
	private MulOverflowOut64() : base(IR.MulOverflowOut64, true, true) { }
}
