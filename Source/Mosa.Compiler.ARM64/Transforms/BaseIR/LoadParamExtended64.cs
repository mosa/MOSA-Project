// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public abstract class LoadParamExtended64 : BaseIRTransform
{
	private readonly BaseInstruction instruction;

	protected LoadParamExtended64(BaseInstruction ir, BaseInstruction instruction) : base(ir, TransformType.Manual | TransformType.Transform)
	{
		this.instruction = instruction;
	}

	public override void Transform(Context context, Transform transform)
	{
		TransformLoad(transform, context, instruction, context.Result, transform.StackFrame, context.Operand1);
	}
}

public sealed class LoadParamSignExtend8x64 : LoadParamExtended64
{
	public static readonly LoadParamSignExtend8x64 Instance = new();
	private LoadParamSignExtend8x64() : base(IR.LoadParamSignExtend8x64, ARM64.Ldrsb64) { }
}

public sealed class LoadParamSignExtend16x64 : LoadParamExtended64
{
	public static readonly LoadParamSignExtend16x64 Instance = new();
	private LoadParamSignExtend16x64() : base(IR.LoadParamSignExtend16x64, ARM64.Ldrsh64) { }
}

public sealed class LoadParamZeroExtend8x64 : LoadParamExtended64
{
	public static readonly LoadParamZeroExtend8x64 Instance = new();
	private LoadParamZeroExtend8x64() : base(IR.LoadParamZeroExtend8x64, ARM64.Ldr8) { }
}

public sealed class LoadParamZeroExtend16x64 : LoadParamExtended64
{
	public static readonly LoadParamZeroExtend16x64 Instance = new();
	private LoadParamZeroExtend16x64() : base(IR.LoadParamZeroExtend16x64, ARM64.Ldr16) { }
}

public sealed class LoadParamZeroExtend32x64 : LoadParamExtended64
{
	public static readonly LoadParamZeroExtend32x64 Instance = new();
	private LoadParamZeroExtend32x64() : base(IR.LoadParamZeroExtend32x64, ARM64.Ldr32) { }
}
