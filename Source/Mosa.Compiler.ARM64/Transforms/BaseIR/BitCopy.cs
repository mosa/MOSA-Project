// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public abstract class BitCopy : BaseIRTransform
{
	private readonly BaseInstruction instruction;
	private readonly bool floatingPointSource;

	private protected BitCopy(BaseInstruction ir, BaseInstruction instruction, bool floatingPointSource)
		: base(ir, TransformType.Manual | TransformType.Transform)
	{
		this.instruction = instruction;
		this.floatingPointSource = floatingPointSource;
	}

	public override void Transform(Context context, Transform transform)
	{
		var operand = floatingPointSource
			? MoveConstantToFloatRegister(transform, context, context.Operand1)
			: MoveConstantToRegister(transform, context, context.Operand1);
		context.SetInstruction(instruction, context.Result, operand);
	}
}

public sealed class BitCopy32ToR4 : BitCopy
{
	public static readonly BitCopy32ToR4 Instance = new();
	private BitCopy32ToR4() : base(IR.BitCopy32ToR4, ARM64.FMovFromInt32, false) { }
}

public sealed class BitCopyR4To32 : BitCopy
{
	public static readonly BitCopyR4To32 Instance = new();
	private BitCopyR4To32() : base(IR.BitCopyR4To32, ARM64.FMovToInt32, true) { }
}

public sealed class BitCopy64ToR8 : BitCopy
{
	public static readonly BitCopy64ToR8 Instance = new();
	private BitCopy64ToR8() : base(IR.BitCopy64ToR8, ARM64.FMovFromInt64, false) { }
}

public sealed class BitCopyR8To64 : BitCopy
{
	public static readonly BitCopyR8To64 Instance = new();
	private BitCopyR8To64() : base(IR.BitCopyR8To64, ARM64.FMovToInt64, true) { }
}
