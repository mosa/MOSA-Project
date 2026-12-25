// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.x86.Intrinsic;

internal static class ScalarBitInstructions
{
	public static readonly BaseInstruction Shuffle = new ShuffleDwords();
	public static readonly BaseInstruction Unpack = new UnpackLowDwords();
	public static readonly BaseInstruction ReadMxcsr = new StoreMxcsr();
	public static readonly BaseInstruction RaiseRoundExceptions = new ConvertExceptionProbe();

	private sealed class StoreMxcsr : X86Instruction
	{
		public StoreMxcsr() : base(0, 1) { }

		public override bool HasUnspecifiedSideEffect => true;

		public override void Emit(Node node, OpcodeEncoder encoder)
		{
			encoder.Append24Bits(0x0FAE5C);
			encoder.Append5Bits(0b00100);
			encoder.Append3Bits(node.Operand1.Register.RegisterCode);
			encoder.Append8Bits(0);
		}
	}

	private sealed class ConvertExceptionProbe : X86Instruction
	{
		public ConvertExceptionProbe() : base(1, 1) { }

		public override bool HasUnspecifiedSideEffect => true;

		public override void Emit(Node node, OpcodeEncoder encoder)
		{
			encoder.Append24Bits(0xF30F2C);
			encoder.Append2Bits(0b11);
			encoder.Append3Bits(node.Result.Register.RegisterCode);
			encoder.Append3Bits(node.Operand1.Register.RegisterCode);
		}
	}

	private sealed class ShuffleDwords : X86Instruction
	{
		public ShuffleDwords() : base(1, 2) { }

		public override void Emit(Node node, OpcodeEncoder encoder)
		{
			encoder.Append24Bits(0x660F70);
			encoder.Append2Bits(0b11);
			encoder.Append3Bits(node.Result.Register.RegisterCode);
			encoder.Append3Bits(node.Operand1.Register.RegisterCode);
			encoder.AppendInteger8(node.Operand2);
		}
	}

	private sealed class UnpackLowDwords : X86Instruction
	{
		public UnpackLowDwords() : base(1, 2) { }

		public override void Emit(Node node, OpcodeEncoder encoder)
		{
			System.Diagnostics.Debug.Assert(node.Result.Register == node.Operand1.Register);
			encoder.Append24Bits(0x660F62);
			encoder.Append2Bits(0b11);
			encoder.Append3Bits(node.Result.Register.RegisterCode);
			encoder.Append3Bits(node.Operand2.Register.RegisterCode);
		}
	}
}
