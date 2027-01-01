// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.BaseIR;

public sealed class ConvertI32ToR4 : BaseIRTransform
{
	public static readonly ConvertI32ToR4 Instance = new();
	private ConvertI32ToR4() : base(IR.ConvertI32ToR4, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.SCvtF32To32, context.Result, operand);
	}
}

public sealed class ConvertI32ToR8 : BaseIRTransform
{
	public static readonly ConvertI32ToR8 Instance = new();
	private ConvertI32ToR8() : base(IR.ConvertI32ToR8, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.SCvtF32To64, context.Result, operand);
	}
}

public sealed class ConvertI64ToR4 : BaseIRTransform
{
	public static readonly ConvertI64ToR4 Instance = new();
	private ConvertI64ToR4() : base(IR.ConvertI64ToR4, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.SCvtF64To32, context.Result, operand);
	}
}

public sealed class ConvertI64ToR8 : BaseIRTransform
{
	public static readonly ConvertI64ToR8 Instance = new();
	private ConvertI64ToR8() : base(IR.ConvertI64ToR8, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.SCvtF64To64, context.Result, operand);
	}
}

public sealed class ConvertU32ToR4 : BaseIRTransform
{
	public static readonly ConvertU32ToR4 Instance = new();
	private ConvertU32ToR4() : base(IR.ConvertU32ToR4, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.UCvtF32To32, context.Result, operand);
	}
}

public sealed class ConvertU32ToR8 : BaseIRTransform
{
	public static readonly ConvertU32ToR8 Instance = new();
	private ConvertU32ToR8() : base(IR.ConvertU32ToR8, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.UCvtF32To64, context.Result, operand);
	}
}

public sealed class ConvertU64ToR4 : BaseIRTransform
{
	public static readonly ConvertU64ToR4 Instance = new();
	private ConvertU64ToR4() : base(IR.ConvertU64ToR4, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.UCvtF64To32, context.Result, operand);
	}
}

public sealed class ConvertU64ToR8 : BaseIRTransform
{
	public static readonly ConvertU64ToR8 Instance = new();
	private ConvertU64ToR8() : base(IR.ConvertU64ToR8, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.UCvtF64To64, context.Result, operand);
	}
}

public sealed class ConvertR4ToI32 : BaseIRTransform
{
	public static readonly ConvertR4ToI32 Instance = new();
	private ConvertR4ToI32() : base(IR.ConvertR4ToI32, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToFloatRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.FCvtZS32To32, context.Result, operand);
	}
}

public sealed class ConvertR8ToI32 : BaseIRTransform
{
	public static readonly ConvertR8ToI32 Instance = new();
	private ConvertR8ToI32() : base(IR.ConvertR8ToI32, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToFloatRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.FCvtZS64To32, context.Result, operand);
	}
}

public abstract class FloatingToInteger : BaseIRTransform
{
	private readonly BaseInstruction instruction;

	protected FloatingToInteger(BaseInstruction ir, BaseInstruction instruction) : base(ir, TransformType.Manual | TransformType.Transform)
	{
		this.instruction = instruction;
	}

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToFloatRegister(transform, context, context.Operand1);
		context.SetInstruction(instruction, context.Result, operand);
	}
}

public sealed class ConvertR4ToI64 : FloatingToInteger
{
	public static readonly ConvertR4ToI64 Instance = new();
	private ConvertR4ToI64() : base(IR.ConvertR4ToI64, ARM64.FCvtZS32To64) { }
}

public sealed class ConvertR8ToI64 : FloatingToInteger
{
	public static readonly ConvertR8ToI64 Instance = new();
	private ConvertR8ToI64() : base(IR.ConvertR8ToI64, ARM64.FCvtZS64To64) { }
}

public sealed class ConvertR4ToU32 : FloatingToInteger
{
	public static readonly ConvertR4ToU32 Instance = new();
	private ConvertR4ToU32() : base(IR.ConvertR4ToU32, ARM64.FCvtZU32To32) { }
}

public sealed class ConvertR8ToU32 : FloatingToInteger
{
	public static readonly ConvertR8ToU32 Instance = new();
	private ConvertR8ToU32() : base(IR.ConvertR8ToU32, ARM64.FCvtZU64To32) { }
}

public sealed class ConvertR4ToU64 : FloatingToInteger
{
	public static readonly ConvertR4ToU64 Instance = new();
	private ConvertR4ToU64() : base(IR.ConvertR4ToU64, ARM64.FCvtZU32To64) { }
}

public sealed class ConvertR8ToU64 : FloatingToInteger
{
	public static readonly ConvertR8ToU64 Instance = new();
	private ConvertR8ToU64() : base(IR.ConvertR8ToU64, ARM64.FCvtZU64To64) { }
}

public sealed class ConvertR4ToR8 : BaseIRTransform
{
	public static readonly ConvertR4ToR8 Instance = new();
	private ConvertR4ToR8() : base(IR.ConvertR4ToR8, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToFloatRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.FCvt32To64, context.Result, operand);
	}
}

public sealed class ConvertR8ToR4 : BaseIRTransform
{
	public static readonly ConvertR8ToR4 Instance = new();
	private ConvertR8ToR4() : base(IR.ConvertR8ToR4, TransformType.Manual | TransformType.Transform) { }

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToFloatRegister(transform, context, context.Operand1);
		context.SetInstruction(ARM64.FCvt64To32, context.Result, operand);
	}
}
