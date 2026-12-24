// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public abstract class FloatingPointBinary : BaseIRTransform
{
	private readonly BaseInstruction instruction;

	protected FloatingPointBinary(BaseInstruction ir, BaseInstruction instruction) : base(ir, TransformType.Manual | TransformType.Transform)
	{
		this.instruction = instruction;
	}

	public override void Transform(Context context, Transform transform)
	{
		Translate(transform, context, instruction, false);
	}
}

public sealed class AddR4 : FloatingPointBinary
{
	public static readonly AddR4 Instance = new();
	private AddR4() : base(IR.AddR4, ARM64.FAdd32) { }
}

public sealed class AddR8 : FloatingPointBinary
{
	public static readonly AddR8 Instance = new();
	private AddR8() : base(IR.AddR8, ARM64.FAdd64) { }
}

public sealed class SubR4 : FloatingPointBinary
{
	public static readonly SubR4 Instance = new();
	private SubR4() : base(IR.SubR4, ARM64.FSub32) { }
}

public sealed class SubR8 : FloatingPointBinary
{
	public static readonly SubR8 Instance = new();
	private SubR8() : base(IR.SubR8, ARM64.FSub64) { }
}

public sealed class MulR4 : FloatingPointBinary
{
	public static readonly MulR4 Instance = new();
	private MulR4() : base(IR.MulR4, ARM64.FMul32) { }
}

public sealed class MulR8 : FloatingPointBinary
{
	public static readonly MulR8 Instance = new();
	private MulR8() : base(IR.MulR8, ARM64.FMul64) { }
}

public sealed class DivR4 : FloatingPointBinary
{
	public static readonly DivR4 Instance = new();
	private DivR4() : base(IR.DivR4, ARM64.FDiv32) { }
}

public sealed class DivR8 : FloatingPointBinary
{
	public static readonly DivR8 Instance = new();
	private DivR8() : base(IR.DivR8, ARM64.FDiv64) { }
}
