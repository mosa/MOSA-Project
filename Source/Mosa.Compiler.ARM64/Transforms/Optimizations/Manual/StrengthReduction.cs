// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.Optimizations.Manual;

public abstract class StrengthReduction : BaseTransform
{
	private readonly BaseInstruction move;
	private readonly bool commutative;
	private readonly bool preserveFlags;
	private readonly bool matchOne;
	private readonly bool zeroResult;

	private protected StrengthReduction(BaseInstruction instruction, BaseInstruction move, bool commutative, bool preserveFlags, bool matchOne, bool zeroResult)
		: base(instruction, TransformType.Manual | TransformType.Optimization)
	{
		this.move = move;
		this.commutative = commutative;
		this.preserveFlags = preserveFlags;
		this.matchOne = matchOne;
		this.zeroResult = zeroResult;
	}

	public override bool Match(Context context, Transform transform)
	{
		if (preserveFlags && context.Node.IsSetFlags)
			return false;

		if (IsStackPointer(context.Result) || IsStackPointer(context.Operand1) || IsStackPointer(context.Operand2))
			return false;

		return commutative ? IsMatch(context.Operand1) || IsMatch(context.Operand2) : IsMatch(context.Operand2);
	}

	public override void Transform(Context context, Transform transform)
	{
		if (zeroResult)
		{
			context.SetInstruction(move, context.Result, context.Result.IsInt32 ? Operand.Constant32_0 : Operand.Constant64_0);
			return;
		}

		var source = IsMatch(context.Operand2) ? context.Operand1 : context.Operand2;
		context.SetInstruction(move, context.Result, source);
	}

	private bool IsMatch(Operand operand)
	{
		return operand != null && (matchOne ? operand.IsConstantOne : operand.IsConstantZero);
	}

	private static bool IsStackPointer(Operand operand)
	{
		return operand != null && operand.IsPhysicalRegister && operand.Register == CPURegister.SP;
	}
}

public abstract class IdentityByZero : StrengthReduction
{
	private protected IdentityByZero(BaseInstruction instruction, BaseInstruction move, bool commutative, bool preserveFlags = false)
		: base(instruction, move, commutative, preserveFlags, false, false)
	{
	}
}

public abstract class IdentityByOne : StrengthReduction
{
	private protected IdentityByOne(BaseInstruction instruction, BaseInstruction move)
		: base(instruction, move, true, false, true, false)
	{
	}
}

public abstract class ZeroResult : StrengthReduction
{
	private protected ZeroResult(BaseInstruction instruction, BaseInstruction move)
		: base(instruction, move, true, false, false, true)
	{
	}
}

public sealed class Add32ByZero : IdentityByZero
{
	public static readonly Add32ByZero Instance = new();
	private Add32ByZero() : base(ARM64.Add32, ARM64.Mov32, true, true) { }
}

public sealed class Add64ByZero : IdentityByZero
{
	public static readonly Add64ByZero Instance = new();
	private Add64ByZero() : base(ARM64.Add64, ARM64.Mov64, true, true) { }
}

public sealed class Sub32ByZero : IdentityByZero
{
	public static readonly Sub32ByZero Instance = new();
	private Sub32ByZero() : base(ARM64.Sub32, ARM64.Mov32, false, true) { }
}

public sealed class Sub64ByZero : IdentityByZero
{
	public static readonly Sub64ByZero Instance = new();
	private Sub64ByZero() : base(ARM64.Sub64, ARM64.Mov64, false, true) { }
}

public sealed class Mul32ByZero : ZeroResult
{
	public static readonly Mul32ByZero Instance = new();
	private Mul32ByZero() : base(ARM64.Mul32, ARM64.Mov32) { }
}

public sealed class Mul64ByZero : ZeroResult
{
	public static readonly Mul64ByZero Instance = new();
	private Mul64ByZero() : base(ARM64.Mul64, ARM64.Mov64) { }
}

public sealed class Mul32ByOne : IdentityByOne
{
	public static readonly Mul32ByOne Instance = new();
	private Mul32ByOne() : base(ARM64.Mul32, ARM64.Mov32) { }
}

public sealed class Mul64ByOne : IdentityByOne
{
	public static readonly Mul64ByOne Instance = new();
	private Mul64ByOne() : base(ARM64.Mul64, ARM64.Mov64) { }
}

public sealed class And32ByZero : ZeroResult
{
	public static readonly And32ByZero Instance = new();
	private And32ByZero() : base(ARM64.And32, ARM64.Mov32) { }
}

public sealed class And64ByZero : ZeroResult
{
	public static readonly And64ByZero Instance = new();
	private And64ByZero() : base(ARM64.And64, ARM64.Mov64) { }
}

public sealed class Or32ByZero : IdentityByZero
{
	public static readonly Or32ByZero Instance = new();
	private Or32ByZero() : base(ARM64.Orr32, ARM64.Mov32, true) { }
}

public sealed class Or64ByZero : IdentityByZero
{
	public static readonly Or64ByZero Instance = new();
	private Or64ByZero() : base(ARM64.Orr64, ARM64.Mov64, true) { }
}

public sealed class Xor32ByZero : IdentityByZero
{
	public static readonly Xor32ByZero Instance = new();
	private Xor32ByZero() : base(ARM64.Eor32, ARM64.Mov32, true) { }
}

public sealed class Xor64ByZero : IdentityByZero
{
	public static readonly Xor64ByZero Instance = new();
	private Xor64ByZero() : base(ARM64.Eor64, ARM64.Mov64, true) { }
}

public sealed class ShiftLeft32ByZero : IdentityByZero
{
	public static readonly ShiftLeft32ByZero Instance = new();
	private ShiftLeft32ByZero() : base(ARM64.Lsl32, ARM64.Mov32, false) { }
}

public sealed class ShiftLeft64ByZero : IdentityByZero
{
	public static readonly ShiftLeft64ByZero Instance = new();
	private ShiftLeft64ByZero() : base(ARM64.Lsl64, ARM64.Mov64, false) { }
}

public sealed class ShiftRight32ByZero : IdentityByZero
{
	public static readonly ShiftRight32ByZero Instance = new();
	private ShiftRight32ByZero() : base(ARM64.Lsr32, ARM64.Mov32, false) { }
}

public sealed class ShiftRight64ByZero : IdentityByZero
{
	public static readonly ShiftRight64ByZero Instance = new();
	private ShiftRight64ByZero() : base(ARM64.Lsr64, ARM64.Mov64, false) { }
}

public sealed class ArithShiftRight32ByZero : IdentityByZero
{
	public static readonly ArithShiftRight32ByZero Instance = new();
	private ArithShiftRight32ByZero() : base(ARM64.Asr32, ARM64.Mov32, false) { }
}

public sealed class ArithShiftRight64ByZero : IdentityByZero
{
	public static readonly ArithShiftRight64ByZero Instance = new();
	private ArithShiftRight64ByZero() : base(ARM64.Asr64, ARM64.Mov64, false) { }
}
