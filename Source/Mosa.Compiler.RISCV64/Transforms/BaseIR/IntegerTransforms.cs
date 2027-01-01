// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;
using Mosa.Compiler.RISCV64.Transforms;

namespace Mosa.Compiler.RISCV64.Transforms.BaseIR;

public sealed class BinaryTransform : BaseRISCV64Transform
{
	private readonly BaseInstruction instruction;
	private readonly bool immediate;
	private readonly bool allowStackOffset;

	public BinaryTransform(BaseInstruction source, BaseInstruction target, bool allowImmediate = false, bool allowStackOffset = false)
		: base(source)
	{
		instruction = target;
		this.immediate = allowImmediate;
		this.allowStackOffset = allowStackOffset;
	}

	public override void Transform(Context context, Transform transform)
	{
		if (allowStackOffset && TryStackAddress(context))
			return;
		var operand1 = MoveConstantToRegister(transform, context, context.Operand1);
		var operand2 = immediate ? MoveConstantToRegisterOrImmediate(transform, context, context.Operand2) : MoveConstantToRegister(transform, context, context.Operand2);
		context.SetInstruction(instruction, context.Result, operand1, operand2);
	}

	private bool TryStackAddress(Context context)
	{
		var operand1 = context.Operand1;
		var operand2 = context.Operand2;
		if (operand2.IsOnStack && IsStackFrame(operand1))
		{
			context.SetInstruction(RISCV64.Addi, context.Result, operand1, operand2);
			context.Node.RetainStackSlot(operand2);
			return true;
		}
		if (operand1.IsOnStack && IsStackFrame(operand2))
		{
			context.SetInstruction(RISCV64.Addi, context.Result, operand2, operand1);
			context.Node.RetainStackSlot(operand1);
			return true;
		}
		return false;
	}

	private static bool IsStackFrame(Operand operand)
	{
		return operand.IsPhysicalRegister && operand.Register == CPURegister.S0;
	}
}

public sealed class ShiftTransform : BaseRISCV64Transform
{
	private readonly BaseInstruction registerInstruction;
	private readonly BaseInstruction immediateInstruction;
	public ShiftTransform(BaseInstruction source, BaseInstruction register, BaseInstruction immediate) : base(source)
	{
		registerInstruction = register;
		immediateInstruction = immediate;
	}

	public override void Transform(Context context, Transform transform)
	{
		var operand1 = MoveConstantToRegister(transform, context, context.Operand1);
		var operand2 = context.Operand2;
		if (operand2.IsResolvedConstant)
		{
			context.SetInstruction(immediateInstruction, context.Result, operand1, operand2);
			return;
		}
		operand2 = MoveConstantToRegister(transform, context, operand2);
		context.SetInstruction(registerInstruction, context.Result, operand1, operand2);
	}
}

public sealed class Binary32Transform : BaseRISCV64Transform
{
	private readonly BaseInstruction instruction;
	public Binary32Transform(BaseInstruction source, BaseInstruction target) : base(source) => instruction = target;

	public override void Transform(Context context, Transform transform)
	{
		var operand1 = MoveConstantToRegister(transform, context, context.Operand1);
		var operand2 = MoveConstantToRegister(transform, context, context.Operand2);
		context.SetInstruction(instruction, context.Result, operand1, operand2);
		context.AppendInstruction(RISCV64.Addiw, context.Result, context.Result, Operand.Constant64_0);
	}
}

public sealed class MultiplyHighTransform : BaseRISCV64Transform
{
	private readonly bool is32Bit;
	private readonly bool unsigned;

	public MultiplyHighTransform(BaseInstruction source, bool is32Bit, bool unsigned) : base(source)
	{
		this.is32Bit = is32Bit;
		this.unsigned = unsigned;
	}

	public override void Transform(Context context, Transform transform)
	{
		var originalResult = context.Result;
		var left = MoveConstantToRegister(transform, context, context.Operand1);
		var right = MoveConstantToRegister(transform, context, context.Operand2);
		if (!is32Bit)
		{
			context.SetInstruction(unsigned ? RISCV64.Mulhu : RISCV64.Mulh, originalResult, left, right);
			return;
		}

		left = Extend32(transform, context, left, unsigned);
		right = Extend32(transform, context, right, unsigned);
		var product = transform.VirtualRegisters.Allocate64();
		context.SetInstruction(RISCV64.Mul, product, left, right);
		context.AppendInstruction(unsigned ? RISCV64.Srli : RISCV64.Srai, originalResult, product, Operand.CreateConstant64(32));
		if (unsigned)
		{
			context.AppendInstruction(RISCV64.Slli, originalResult, originalResult, Operand.CreateConstant64(32));
			context.AppendInstruction(RISCV64.Srli, originalResult, originalResult, Operand.CreateConstant64(32));
		}
		else
		{
			context.AppendInstruction(RISCV64.Addiw, originalResult, originalResult, Operand.Constant64_0);
		}
	}

	private static Operand Extend32(Transform transform, Context context, Operand operand, bool unsigned)
	{
		var extended = transform.VirtualRegisters.Allocate64();
		var before = context.InsertBefore();
		before.SetInstruction(RISCV64.Slli, extended, operand, Operand.CreateConstant64(32));
		before.AppendInstruction(unsigned ? RISCV64.Srli : RISCV64.Srai, extended, extended, Operand.CreateConstant64(32));
		return extended;
	}
}

public sealed class DivideTransform : BaseRISCV64Transform
{
	private readonly BaseInstruction instruction;
	private readonly bool is32Bit;
	private readonly bool unsigned;

	public DivideTransform(BaseInstruction source, BaseInstruction target, bool is32Bit, bool unsigned = false) : base(source)
	{
		this.instruction = target;
		this.is32Bit = is32Bit;
		this.unsigned = unsigned;
	}

	public override void Transform(Context context, Transform transform)
	{
		var operand1 = MoveConstantToRegister(transform, context, context.Operand1);
		var operand2 = MoveConstantToRegister(transform, context, context.Operand2);
		var originalResult = context.Result;
		var result = originalResult;
		if (is32Bit && unsigned)
			result = transform.VirtualRegisters.Allocate64();

		context.SetInstruction(instruction, result, operand1, operand2);
		if (!is32Bit)
			return;

		if (unsigned)
		{
			context.AppendInstruction(RISCV64.Slli, originalResult, result, Operand.CreateConstant64(32));
			context.AppendInstruction(RISCV64.Srli, originalResult, originalResult, Operand.CreateConstant64(32));
		}
		else
		{
			context.AppendInstruction(RISCV64.Addiw, originalResult, result, Operand.Constant64_0);
		}
	}
}

public sealed class CarryInTransform : BaseRISCV64Transform
{
	private readonly bool subtract;
	private readonly bool is32Bit;

	public CarryInTransform(BaseInstruction source, bool subtract, bool is32Bit) : base(source)
	{
		this.subtract = subtract;
		this.is32Bit = is32Bit;
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var left = MoveConstantToRegister(transform, context, context.Operand1);
		var right = MoveConstantToRegister(transform, context, context.Operand2);
		var carry = MoveConstantToRegister(transform, context, context.Operand3);
		var intermediate = transform.VirtualRegisters.Allocate(result);
		var instruction = subtract
			? is32Bit ? RISCV64.Subw : RISCV64.Sub
			: is32Bit ? RISCV64.Addw : RISCV64.Add;
		context.SetInstruction(instruction, intermediate, left, right);
		context.AppendInstruction(instruction, result, intermediate, carry);
	}
}

public sealed class CarryTransform : BaseRISCV64Transform
{
	private readonly bool subtract;
	private readonly bool is32Bit;

	public CarryTransform(BaseInstruction source, bool subtract, bool is32Bit) : base(source)
	{
		this.subtract = subtract;
		this.is32Bit = is32Bit;
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var flag = context.Result2;
		var left = MoveConstantToRegister(transform, context, context.Operand1);
		var right = MoveConstantToRegister(transform, context, context.Operand2);
		var arithmetic = subtract
			? is32Bit ? RISCV64.Subw : RISCV64.Sub
			: is32Bit ? RISCV64.Addw : RISCV64.Add;
		context.SetInstruction(arithmetic, result, left, right);

		if (is32Bit)
		{
			left = ZeroExtend32(transform, context, left);
			right = ZeroExtend32(transform, context, right);
			if (!subtract)
				result = ZeroExtend32(transform, context, result);
		}

		if (subtract)
			context.AppendInstruction(RISCV64.Sltu, flag, left, right);
		else
			context.AppendInstruction(RISCV64.Sltu, flag, result, left);
	}

	private static Operand ZeroExtend32(Transform transform, Context context, Operand operand)
	{
		var extended = transform.VirtualRegisters.Allocate64();
		context.AppendInstruction(RISCV64.Slli, extended, operand, Operand.CreateConstant64(32));
		context.AppendInstruction(RISCV64.Srli, extended, extended, Operand.CreateConstant64(32));
		return extended;
	}
}

public sealed class OverflowTransform : BaseRISCV64Transform
{
	private readonly bool subtract;
	private readonly bool is32Bit;

	public OverflowTransform(BaseInstruction source, bool subtract, bool is32Bit) : base(source)
	{
		this.subtract = subtract;
		this.is32Bit = is32Bit;
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var flag = context.Result2;
		var left = MoveConstantToRegister(transform, context, context.Operand1);
		var right = MoveConstantToRegister(transform, context, context.Operand2);
		var arithmetic = subtract
			? is32Bit ? RISCV64.Subw : RISCV64.Sub
			: is32Bit ? RISCV64.Addw : RISCV64.Add;
		context.SetInstruction(arithmetic, result, left, right);

		if (is32Bit)
		{
			left = SignExtend32(transform, context, left);
			right = SignExtend32(transform, context, right);
			result = SignExtend32(transform, context, result);
		}

		var first = transform.VirtualRegisters.Allocate64();
		var second = transform.VirtualRegisters.Allocate64();
		var signs = transform.VirtualRegisters.Allocate64();
		var zero = new PhysicalRegisters(false).Allocate64(CPURegister.Zero);
		if (subtract)
		{
			context.AppendInstruction(RISCV64.Xor, first, left, right);
			context.AppendInstruction(RISCV64.Xor, second, left, result);
		}
		else
		{
			context.AppendInstruction(RISCV64.Xor, first, left, result);
			context.AppendInstruction(RISCV64.Xor, second, right, result);
		}
		context.AppendInstruction(RISCV64.And, signs, first, second);
		context.AppendInstruction(RISCV64.Slt, flag, signs, zero);
	}

	private static Operand SignExtend32(Transform transform, Context context, Operand operand)
	{
		var extended = transform.VirtualRegisters.Allocate64();
		context.AppendInstruction(RISCV64.Slli, extended, operand, Operand.CreateConstant64(32));
		context.AppendInstruction(RISCV64.Srai, extended, extended, Operand.CreateConstant64(32));
		return extended;
	}
}

public sealed class MultiplyCarryTransform : BaseRISCV64Transform
{
	private readonly bool is32Bit;

	public MultiplyCarryTransform(BaseInstruction source, bool is32Bit) : base(source) => this.is32Bit = is32Bit;

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var carry = context.Result2;
		var left = MoveConstantToRegister(transform, context, context.Operand1);
		var right = MoveConstantToRegister(transform, context, context.Operand2);
		var high = transform.VirtualRegisters.Allocate64();
		var zero = new PhysicalRegisters(false).Allocate64(CPURegister.Zero);

		if (is32Bit)
		{
			left = ZeroExtend32Before(transform, context, left);
			right = ZeroExtend32Before(transform, context, right);
			var product = transform.VirtualRegisters.Allocate64();
			context.SetInstruction(RISCV64.Mul, product, left, right);
			context.AppendInstruction(RISCV64.Mulw, result, left, right);
			context.AppendInstruction(RISCV64.Srli, high, product, Operand.CreateConstant64(32));
		}
		else
		{
			context.SetInstruction(RISCV64.Mul, result, left, right);
			context.AppendInstruction(RISCV64.Mulhu, high, left, right);
		}

		context.AppendInstruction(RISCV64.Sltu, carry, zero, high);
	}

	private static Operand ZeroExtend32Before(Transform transform, Context context, Operand operand)
	{
		var extended = transform.VirtualRegisters.Allocate64();
		var insertion = context.InsertBefore();
		insertion.SetInstruction(RISCV64.Slli, extended, operand, Operand.CreateConstant64(32));
		insertion.AppendInstruction(RISCV64.Srli, extended, extended, Operand.CreateConstant64(32));
		return extended;
	}
}

public sealed class MultiplyOverflowTransform : BaseRISCV64Transform
{
	private readonly bool is32Bit;

	public MultiplyOverflowTransform(BaseInstruction source, bool is32Bit) : base(source) => this.is32Bit = is32Bit;

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var flag = context.Result2;
		var left = MoveConstantToRegister(transform, context, context.Operand1);
		var right = MoveConstantToRegister(transform, context, context.Operand2);
		var fullProduct = transform.VirtualRegisters.Allocate64();
		var expectedHigh = transform.VirtualRegisters.Allocate64();
		var actualHigh = transform.VirtualRegisters.Allocate64();

		if (is32Bit)
		{
			left = SignExtend32Before(transform, context, left);
			right = SignExtend32Before(transform, context, right);
			context.SetInstruction(RISCV64.Mul, fullProduct, left, right);
			context.AppendInstruction(RISCV64.Mulw, result, left, right);
			context.AppendInstruction(RISCV64.Srai, expectedHigh, fullProduct, Operand.CreateConstant64(32));
			var extendedResult = SignExtend32(transform, context, result);
			context.AppendInstruction(RISCV64.Srai, actualHigh, extendedResult, Operand.CreateConstant64(32));
		}
		else
		{
			context.SetInstruction(RISCV64.Mul, result, left, right);
			context.AppendInstruction(RISCV64.Mulh, actualHigh, left, right);
			context.AppendInstruction(RISCV64.Srai, expectedHigh, result, Operand.CreateConstant64(63));
		}

		context.AppendInstruction(RISCV64.Xor, flag, expectedHigh, actualHigh);
		context.AppendInstruction(RISCV64.Sltu, flag, new PhysicalRegisters(false).Allocate64(CPURegister.Zero), flag);
	}

	private static Operand SignExtend32Before(Transform transform, Context context, Operand operand)
	{
		var extended = transform.VirtualRegisters.Allocate64();
		var insertion = context.InsertBefore();
		insertion.SetInstruction(RISCV64.Slli, extended, operand, Operand.CreateConstant64(32));
		insertion.AppendInstruction(RISCV64.Srai, extended, extended, Operand.CreateConstant64(32));
		return extended;
	}

	private static Operand SignExtend32(Transform transform, Context context, Operand operand)
	{
		var extended = transform.VirtualRegisters.Allocate64();
		context.AppendInstruction(RISCV64.Slli, extended, operand, Operand.CreateConstant64(32));
		context.AppendInstruction(RISCV64.Srai, extended, extended, Operand.CreateConstant64(32));
		return extended;
	}
}

public sealed class AddressOfTransform : BaseRISCV64Transform
{
	public AddressOfTransform() : base(IR.AddressOf) { }

	public override bool Match(Context context, Transform transform) => context.Operand1.IsLabel || context.Operand1.IsStaticField;

	public override void Transform(Context context, Transform transform)
	{
		context.SetInstruction(RISCV64.LoadAddress, context.Result, context.Operand1);
	}
}

public sealed class UnaryTransform : BaseRISCV64Transform
{
	private readonly bool negate;
	private readonly bool is32Bit;

	public UnaryTransform(BaseInstruction source, bool negate, bool is32Bit) : base(source)
	{
		this.negate = negate;
		this.is32Bit = is32Bit;
	}

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var operand = MoveConstantToRegister(transform, context, context.Operand1);
		if (negate)
		{
			var zero = new PhysicalRegisters(false).Allocate64(CPURegister.Zero);
			context.SetInstruction(is32Bit ? RISCV64.Subw : RISCV64.Sub, result, zero, operand);
			return;
		}

		context.SetInstruction(RISCV64.Xori, result, operand, Operand.CreateConstant64(-1));
		if (is32Bit)
			context.AppendInstruction(RISCV64.Addiw, result, result, Operand.Constant64_0);
	}
}

public sealed class MoveTransform : BaseRISCV64Transform
{
	private readonly bool canonical32;
	public MoveTransform(BaseInstruction source, bool canonical32 = false) : base(source) => this.canonical32 = canonical32;

	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var source = MoveConstantToRegister(transform, context, context.Operand1);
		if (canonical32)
		{
			context.SetInstruction(RISCV64.Addiw, result, source, Operand.Constant64_0);
			return;
		}
		context.Empty();
		new Architecture().InsertMoveInstruction(context, result, source);
	}
}

public sealed class LoadTransform : BaseRISCV64Transform
{
	private readonly BaseInstruction instruction;
	private readonly bool canonical32;
	public LoadTransform(BaseInstruction source, BaseInstruction target, bool canonical32 = false) : base(source)
	{
		this.instruction = target;
		this.canonical32 = canonical32;
	}
	public override void Transform(Context context, Transform transform)
	{
		TransformLoad(transform, context, instruction);
		if (canonical32)
			context.AppendInstruction(RISCV64.Addiw, context.Result, context.Result, Operand.Constant64_0);
	}
}

public sealed class StoreTransform : BaseRISCV64Transform
{
	private readonly BaseInstruction instruction;
	public StoreTransform(BaseInstruction source, BaseInstruction target) : base(source) => instruction = target;
	public override void Transform(Context context, Transform transform) => TransformStore(transform, context, instruction);
}

public sealed class LoadParamTransform : BaseRISCV64Transform
{
	private readonly BaseInstruction instruction;
	private readonly bool canonical32;
	public LoadParamTransform(BaseInstruction source, BaseInstruction target, bool canonical32 = false) : base(source)
	{
		this.instruction = target;
		this.canonical32 = canonical32;
	}
	public override void Transform(Context context, Transform transform)
	{
		var result = context.Result;
		var offset = context.Operand1;
		context.SetInstruction(instruction, result, transform.StackFrame, offset);
		if (canonical32)
			context.AppendInstruction(RISCV64.Addiw, result, result, Operand.Constant64_0);
	}
}

public sealed class StoreParamTransform : BaseRISCV64Transform
{
	private readonly BaseInstruction instruction;
	public StoreParamTransform(BaseInstruction source, BaseInstruction target) : base(source) => instruction = target;
	public override void Transform(Context context, Transform transform)
	{
		var offset = context.Operand1;
		var value = context.Operand2;
		if (value.IsFloatingPoint && (value.IsLabel || value.IsConstant && !value.IsOnStack))
			value = FloatingPointBinaryTransform.MoveConstantToFloatRegister(context, transform, value);
		else if (!value.IsFloatingPoint)
			value = MoveConstantToRegister(transform, context, value);
		context.SetInstruction(instruction, null, transform.StackFrame, offset, value);
	}
}

public sealed class CompareTransform : BaseRISCV64Transform
{
	private readonly bool branch;
	private readonly bool is32Bit;
	public CompareTransform(BaseInstruction source, bool branch, bool is32Bit = false) : base(source)
	{
		this.branch = branch;
		this.is32Bit = is32Bit;
	}
	public override void Transform(Context context, Transform transform) => Compare(transform, context, branch, is32Bit);
}

public sealed class JumpTransform : BaseRISCV64Transform
{
	public JumpTransform() : base(IR.Jmp) { }
	public override void Transform(Context context, Transform transform) => context.SetInstruction(RISCV64.J, context.BranchTarget1);
}

public sealed class CallTransform : BaseRISCV64Transform
{
	public CallTransform() : base(IR.CallDirect) { }
	public override void Transform(Context context, Transform transform)
	{
		var target = context.Operand1;
		if (target.IsUnresolvedConstant)
		{
			var address = transform.VirtualRegisters.Allocate64();
			context.SetInstruction(RISCV64.LoadAddress, address, target);
			context.AppendInstruction(RISCV64.CallRegister, null, address);
			return;
		}
		target = MoveConstantToRegister(transform, context, target);
		context.SetInstruction(RISCV64.CallRegister, null, target);
	}
}

public sealed class NopTransform : BaseRISCV64Transform
{
	public NopTransform() : base(IR.Nop) { }
	public override void Transform(Context context, Transform transform) => context.Empty();
}

public sealed class ExtendTransform : BaseRISCV64Transform
{
	private readonly bool signed;
	private readonly int bits;
	public ExtendTransform(BaseInstruction source, bool signed, int bits) : base(source)
	{
		this.signed = signed;
		this.bits = bits;
	}

	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToRegister(transform, context, context.Operand1);
		var shift = 64 - bits;
		context.SetInstruction(RISCV64.Slli, context.Result, operand, Operand.CreateConstant64((ulong)shift));
		context.AppendInstruction(signed ? RISCV64.Srai : RISCV64.Srli, context.Result, context.Result, Operand.CreateConstant64((ulong)shift));
	}
}

public sealed class Canonical32Transform : BaseRISCV64Transform
{
	public Canonical32Transform(BaseInstruction source) : base(source) { }
	public override void Transform(Context context, Transform transform)
	{
		var operand = MoveConstantToRegister(transform, context, context.Operand1);
		context.SetInstruction(RISCV64.Addiw, context.Result, operand, Operand.Constant64_0);
	}
}

public static class IntegerTransforms
{
	public static readonly List<BaseTransform> List = new()
	{
		new AddressOfTransform(),
		new BinaryTransform(IR.Add32, RISCV64.Addw),
		new BinaryTransform(IR.Add64, RISCV64.Add, allowStackOffset: true),
		new BinaryTransform(IR.AddManagedPointer, RISCV64.Add, allowStackOffset: true),
		new BinaryTransform(IR.Sub32, RISCV64.Subw),
		new BinaryTransform(IR.Sub64, RISCV64.Sub),
		new BinaryTransform(IR.SubManagedPointer, RISCV64.Sub),
		new UnaryTransform(IR.Neg32, true, true),
		new UnaryTransform(IR.Neg64, true, false),
		new UnaryTransform(IR.Not32, false, true),
		new UnaryTransform(IR.Not64, false, false),
		new CarryInTransform(IR.AddCarryIn32, false, true),
		new CarryInTransform(IR.AddCarryIn64, false, false),
		new CarryInTransform(IR.SubCarryIn32, true, true),
		new CarryInTransform(IR.SubCarryIn64, true, false),
		new CarryTransform(IR.AddCarryOut32, false, true),
		new CarryTransform(IR.AddCarryOut64, false, false),
		new CarryTransform(IR.SubCarryOut32, true, true),
		new CarryTransform(IR.SubCarryOut64, true, false),
		new OverflowTransform(IR.AddOverflowOut32, false, true),
		new OverflowTransform(IR.AddOverflowOut64, false, false),
		new OverflowTransform(IR.SubOverflowOut32, true, true),
		new OverflowTransform(IR.SubOverflowOut64, true, false),
		new BinaryTransform(IR.MulSigned32, RISCV64.Mulw),
		new BinaryTransform(IR.MulSigned64, RISCV64.Mul),
		new MultiplyCarryTransform(IR.MulCarryOut32, true),
		new MultiplyCarryTransform(IR.MulCarryOut64, false),
		new MultiplyOverflowTransform(IR.MulOverflowOut32, true),
		new MultiplyOverflowTransform(IR.MulOverflowOut64, false),
		new BinaryTransform(IR.MulUnsigned32, RISCV64.Mulw),
		new BinaryTransform(IR.MulUnsigned64, RISCV64.Mul),
		new MultiplyHighTransform(IR.MulHs32, true, false),
		new MultiplyHighTransform(IR.MulHs64, false, false),
		new MultiplyHighTransform(IR.MulHu32, true, true),
		new MultiplyHighTransform(IR.MulHu64, false, true),
		new DivideTransform(IR.DivSigned32, RISCV64.Divw, true),
		new DivideTransform(IR.DivSigned64, RISCV64.Div, false),
		new DivideTransform(IR.DivUnsigned32, RISCV64.Divuw, true, true),
		new DivideTransform(IR.DivUnsigned64, RISCV64.Divu, false),
		new DivideTransform(IR.RemSigned32, RISCV64.Remw, true),
		new DivideTransform(IR.RemSigned64, RISCV64.Rem, false),
		new DivideTransform(IR.RemUnsigned32, RISCV64.Remuw, true, true),
		new DivideTransform(IR.RemUnsigned64, RISCV64.Remu, false),
		new Binary32Transform(IR.And32, RISCV64.And),
		new BinaryTransform(IR.And64, RISCV64.And),
		new Binary32Transform(IR.Or32, RISCV64.Or),
		new BinaryTransform(IR.Or64, RISCV64.Or),
		new Binary32Transform(IR.Xor32, RISCV64.Xor),
		new BinaryTransform(IR.Xor64, RISCV64.Xor),
		new ShiftTransform(IR.ShiftLeft32, RISCV64.Sllw, RISCV64.Slliw),
		new ShiftTransform(IR.ShiftLeft64, RISCV64.Sll, RISCV64.Slli),
		new ShiftTransform(IR.ShiftRight32, RISCV64.Srlw, RISCV64.Srliw),
		new ShiftTransform(IR.ShiftRight64, RISCV64.Srl, RISCV64.Srli),
		new ShiftTransform(IR.ArithShiftRight32, RISCV64.Sraw, RISCV64.Sraiw),
		new ShiftTransform(IR.ArithShiftRight64, RISCV64.Sra, RISCV64.Srai),
		new MoveTransform(IR.Move32, true),
		new MoveTransform(IR.Move64),
		new MoveTransform(IR.MoveObject),
		new MoveTransform(IR.MoveManagedPointer),
		new MoveTransform(IR.Truncate64x32, true),
		new MoveTransform(IR.GetLow32, true),
		new ExtendTransform(IR.SignExtend8x32, true, 8),
		new ExtendTransform(IR.SignExtend8x64, true, 8),
		new ExtendTransform(IR.SignExtend16x32, true, 16),
		new ExtendTransform(IR.SignExtend16x64, true, 16),
		new ExtendTransform(IR.SignExtend32x64, true, 32),
		new ExtendTransform(IR.ZeroExtend8x32, false, 8),
		new ExtendTransform(IR.ZeroExtend8x64, false, 8),
		new ExtendTransform(IR.ZeroExtend16x32, false, 16),
		new ExtendTransform(IR.ZeroExtend16x64, false, 16),
		new ExtendTransform(IR.ZeroExtend32x64, false, 32),
		new LoadTransform(IR.Load32, RISCV64.Lw),
		new LoadTransform(IR.Load64, RISCV64.Ld),
		new LoadTransform(IR.LoadObject, RISCV64.Ld),
		new LoadTransform(IR.LoadManagedPointer, RISCV64.Ld),
		new LoadTransform(IR.LoadSignExtend8x32, RISCV64.Lb),
		new LoadTransform(IR.LoadSignExtend8x64, RISCV64.Lb),
		new LoadTransform(IR.LoadSignExtend16x32, RISCV64.Lh),
		new LoadTransform(IR.LoadSignExtend16x64, RISCV64.Lh),
		new LoadTransform(IR.LoadSignExtend32x64, RISCV64.Lw),
		new LoadTransform(IR.LoadZeroExtend8x32, RISCV64.Lbu, true),
		new LoadTransform(IR.LoadZeroExtend8x64, RISCV64.Lbu),
		new LoadTransform(IR.LoadZeroExtend16x32, RISCV64.Lhu, true),
		new LoadTransform(IR.LoadZeroExtend16x64, RISCV64.Lhu),
		new LoadTransform(IR.LoadZeroExtend32x64, RISCV64.Lwu),
		new StoreTransform(IR.Store8, RISCV64.Sb),
		new StoreTransform(IR.Store16, RISCV64.Sh),
		new StoreTransform(IR.Store32, RISCV64.Sw),
		new StoreTransform(IR.Store64, RISCV64.Sd),
		new StoreTransform(IR.StoreObject, RISCV64.Sd),
		new StoreTransform(IR.StoreManagedPointer, RISCV64.Sd),
		new LoadParamTransform(IR.LoadParam32, RISCV64.Lw),
		new LoadParamTransform(IR.LoadParam64, RISCV64.Ld),
		new LoadParamTransform(IR.LoadParamObject, RISCV64.Ld),
		new LoadParamTransform(IR.LoadParamManagedPointer, RISCV64.Ld),
		new LoadParamTransform(IR.LoadParamSignExtend8x32, RISCV64.Lb),
		new LoadParamTransform(IR.LoadParamSignExtend8x64, RISCV64.Lb),
		new LoadParamTransform(IR.LoadParamSignExtend16x32, RISCV64.Lh),
		new LoadParamTransform(IR.LoadParamSignExtend16x64, RISCV64.Lh),
		new LoadParamTransform(IR.LoadParamSignExtend32x64, RISCV64.Lw),
		new LoadParamTransform(IR.LoadParamZeroExtend8x32, RISCV64.Lbu, true),
		new LoadParamTransform(IR.LoadParamZeroExtend8x64, RISCV64.Lbu),
		new LoadParamTransform(IR.LoadParamZeroExtend16x32, RISCV64.Lhu, true),
		new LoadParamTransform(IR.LoadParamZeroExtend16x64, RISCV64.Lhu),
		new LoadParamTransform(IR.LoadParamZeroExtend32x64, RISCV64.Lwu),
		new StoreParamTransform(IR.StoreParam8, RISCV64.Sb),
		new StoreParamTransform(IR.StoreParam16, RISCV64.Sh),
		new StoreParamTransform(IR.StoreParam32, RISCV64.Sw),
		new StoreParamTransform(IR.StoreParam64, RISCV64.Sd),
		new StoreParamTransform(IR.StoreParamObject, RISCV64.Sd),
		new StoreParamTransform(IR.StoreParamManagedPointer, RISCV64.Sd),
		new CompareTransform(IR.Compare32x32, false, true),
		new CompareTransform(IR.Compare32x64, false, true),
		new CompareTransform(IR.Compare64x32, false),
		new CompareTransform(IR.Compare64x64, false),
		new CompareTransform(IR.CompareObject, false),
		new CompareTransform(IR.CompareManagedPointer, false),
		new CompareTransform(IR.Branch32, true, true),
		new CompareTransform(IR.Branch64, true),
		new CompareTransform(IR.BranchObject, true),
		new CompareTransform(IR.BranchManagedPointer, true),
		new JumpTransform(),
		new CallTransform(),
		new NopTransform(),
	};
}
