// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using Mosa.Compiler.Common.Exceptions;
using Mosa.Compiler.Framework.Linker;

namespace Mosa.Compiler.Framework;

public sealed class OpcodeEncoder
{
	public int Position => Emitter.CurrentPosition + (BitCount / 8);

	public byte BitPosition => (byte)(BitCount % 8);

	private CodeEmitter Emitter;

	private ulong DataBits;
	private int BitCount;

	private readonly int Size = 8;

	private bool SuppressFlag;
	private byte SuppressValue;

	public OpcodeEncoder(int size)
	{
		Size = size;
		SuppressFlag = false;
		Reset();
	}

	public bool CheckOpcodeAlignment()
	{
		return BitCount % 8 == 0;
	}

	public void SetEmitter(CodeEmitter emitter)
	{
		Emitter = emitter;
	}

	private void Reset()
	{
		DataBits = 0;
		BitCount = 0;
	}

	private void Emit()
	{
		if (BitCount == 8 && Size == 8)
		{
			if (SuppressFlag)
			{
				SuppressFlag = false;

				if (DataBits == SuppressValue)
				{
					Reset();
					return;
				}
			}

			Emitter.WriteByte((byte)DataBits);
			Reset();
		}
		else if (BitCount == 32 && Size == 32)
		{
			Emitter.WriteByte((byte)DataBits);
			Emitter.WriteByte((byte)(DataBits >> 8));
			Emitter.WriteByte((byte)(DataBits >> 16));
			Emitter.WriteByte((byte)(DataBits >> 24));
			Reset();
		}
	}

	public void AppendBit(bool value)
	{
		BitCount++;

		if (value)
		{
			DataBits |= 1u << (Size - BitCount);
		}

		Emit();
	}

	private void AppendBits(ulong value, int size)
	{
		if (Size == 8 && BitCount == 0 && size == 8)
		{
			DataBits = value;
			BitCount = size;
			Emit();
		}
		else
		{
			for (var i = size - 1; i >= 0; i--)
			{
				AppendBit((byte)((value >> i) & 1));
			}
		}
	}

	public void AppendBit(uint value)
	{
		AppendBit((value & 0x1) != 0);
	}

	public void Append1Bit(int value)
	{
		AppendBit((value & 0x1) != 0);
	}

	public void Append1Bit(uint value)
	{
		AppendBit((value & 0x1) != 0);
	}

	public void Append1BitNot(uint value)
	{
		AppendBit(~value & 0x1);
	}

	public void Append2Bits(uint value)
	{
		AppendBits(value, 2);
	}

	public void Append3Bits(uint value)
	{
		AppendBits(value, 3);
	}

	public void Append3BitsNot(uint value)
	{
		AppendBits((byte)~value, 3);
	}

	public void Append4Bits(byte value)
	{
		AppendBits(value, 4);
	}

	public void Append4BitsNot(uint value)
	{
		AppendBits(~value, 4);
	}

	public void Append4Bits(uint value)
	{
		AppendBits(value, 4);
	}

	public void AppendNibble(byte value)
	{
		AppendBits(value, 4);
	}

	public void AppendNibble(uint value)
	{
		AppendBits(value, 4);
	}

	public void Append5Bits(uint value)
	{
		AppendBits(value, 5);
	}

	public void Append6Bits(uint value)
	{
		AppendBits(value, 6);
	}

	public void Append7Bits(uint value)
	{
		AppendBits(value, 7);
	}

	public void Append8Bits(byte value)
	{
		AppendBits(value, 8);
	}

	public void AppendByte(byte value)
	{
		AppendBits(value, 8);
	}

	public void Append12Bits(uint value)
	{
		AppendBits(value, 12);
	}

	public void Append14Bits(uint value)
	{
		AppendBits(value, 14);
	}

	public void Append16Bits(ushort value)
	{
		AppendBits(value, 16);
	}

	public void Append16Bits(uint value)
	{
		AppendBits(value, 16);
	}

	public void AppendShort(ushort value)
	{
		AppendBits(value, 16);
	}

	public void Append24Bits(uint value)
	{
		AppendBits(value, 24);
	}

	public void Append32Bits(uint value)
	{
		AppendBits(value, 32);
	}

	public void AppendLong(ulong value)
	{
		AppendBits(value, 64);
	}

	public void Append64Bits(ulong value)
	{
		AppendBits(value, 64);
	}

	public void AppendInteger8(uint value)
	{
		AppendByte((byte)value);
	}

	public void AppendInteger16(uint value)
	{
		AppendByte((byte)value);
		AppendByte((byte)(value >> 8));
	}

	public void AppendInteger24(uint value)
	{
		AppendByte((byte)value);
		AppendByte((byte)(value >> 8));
		AppendByte((byte)(value >> 16));
	}

	public void AppendInteger32(uint value)
	{
		AppendByte((byte)value);
		AppendByte((byte)(value >> 8));
		AppendByte((byte)(value >> 16));
		AppendByte((byte)(value >> 24));
	}

	public void AppendInteger64(ulong value)
	{
		AppendByte((byte)value);
		AppendByte((byte)(value >> 8));
		AppendByte((byte)(value >> 16));
		AppendByte((byte)(value >> 24));
		AppendByte((byte)(value >> 32));
		AppendByte((byte)(value >> 40));
		AppendByte((byte)(value >> 48));
		AppendByte((byte)(value >> 56));
	}

	public void AppendInteger8(Operand operand)
	{
		Debug.Assert(operand.IsConstant);
		Debug.Assert(BitPosition == 0);

		if (operand.IsResolvedConstant)
		{
			AppendInteger8(operand.ConstantUnsigned32);
		}
		else
		{
			Emitter.EmitLink(Emitter.CurrentPosition, operand, 0, operand.ConstantSigned64, 0, 8, 0);

			AppendInteger8(0);
		}
	}

	public void AppendInteger16(Operand operand)
	{
		Debug.Assert(operand.IsConstant);
		Debug.Assert(BitPosition == 0);

		if (operand.IsResolvedConstant)
		{
			AppendInteger16(operand.ConstantUnsigned32);
		}
		else
		{
			Emitter.EmitLink(Emitter.CurrentPosition, operand, 0, operand.ConstantSigned64, 0, 16, 0);

			AppendInteger16(0);
		}
	}

	public void AppendInteger32(Operand operand)
	{
		Debug.Assert(operand.IsConstant);
		Debug.Assert(BitPosition == 0);

		if (operand.IsResolvedConstant)
		{
			AppendInteger32(operand.ConstantUnsigned32);
		}
		else
		{
			Emitter.EmitLink(Emitter.CurrentPosition, operand, 0, operand.ConstantSigned64, 0, 32, 0);

			AppendInteger32(0);
		}
	}

	public void AppendInteger32WithOffset(Operand operand, Operand offset)
	{
		Debug.Assert(operand.IsConstant);
		Debug.Assert(offset.IsResolvedConstant);
		Debug.Assert(BitPosition == 0);

		if (operand.IsResolvedConstant)
		{
			AppendInteger32((uint)(operand.ConstantSigned32 + offset.ConstantSigned32));
		}
		else
		{
			Emitter.EmitLink(Emitter.CurrentPosition, operand, 0, operand.ConstantSigned64 + offset.ConstantSigned32, 0, 32, 0);

			AppendInteger32(0);
		}
	}

	public void AppendInteger64WithOffset(Operand operand, Operand offset)
	{
		Debug.Assert(operand.IsConstant);
		Debug.Assert(offset.IsResolvedConstant);
		Debug.Assert(BitPosition == 0);

		if (operand.IsResolvedConstant)
		{
			AppendInteger64((ulong)(operand.ConstantSigned64 + offset.ConstantSigned64));
		}
		else
		{
			Emitter.EmitLink(Emitter.CurrentPosition, operand, 0, operand.ConstantSigned64 + offset.ConstantSigned64, 0, 64, 0);

			AppendInteger64(0);
		}
	}

	public void AppendInteger64(Operand operand)
	{
		Debug.Assert(operand.IsConstant);
		Debug.Assert(BitPosition == 0);

		if (operand.IsResolvedConstant)
		{
			AppendInteger64(operand.ConstantUnsigned64);
		}
		else
		{
			Emitter.EmitLink(Emitter.CurrentPosition, operand, 0, operand.ConstantSigned64, 0, 64, 0);

			AppendInteger64(0);
		}
	}

	public void Append2BitScale(Operand operand)
	{
		var v = operand.ConstantUnsigned32;

		switch (v)
		{
			case 1: Append2Bits(0); return;
			case 2: Append2Bits(1); return;
			case 4: Append2Bits(2); return;
			case 8: Append2Bits(3); return;
		}
	}

	public void AppendNBitImmediate(Operand operand, byte size, byte shift, long offset = 0)
	{
		Debug.Assert(operand.IsConstant);

		if (size == 0 || size > 64 || (Size == 32 && BitCount + size > Size))
			throw new ArgumentOutOfRangeException(nameof(size), "Immediate field extends beyond the opcode word.");
		if (shift >= 64)
			throw new ArgumentOutOfRangeException(nameof(shift));

		if (operand.IsResolvedConstant)
		{
			AppendBits((ulong)((operand.ConstantSigned64 + offset) >> shift), size);
		}
		else
		{
			byte patchContainerSize = 0;
			byte patchBitOffset = 0;

			if (Size == 32)
			{
				patchContainerSize = 32;
				patchBitOffset = (byte)(Size - BitCount - size);
			}
			else if (size <= 8 && BitCount + size <= 8)
			{
				patchContainerSize = 8;
				patchBitOffset = (byte)(8 - BitCount - size);
			}
			else if (BitCount != 0)
			{
				throw new ArgumentOutOfRangeException(nameof(size), "Byte-aligned immediate relocations cannot start inside a partial byte.");
			}

			Emitter.EmitLink(Emitter.CurrentPosition, operand, 0, operand.ConstantSigned64 + offset, patchBitOffset, size, shift, patchContainerSize);

			AppendBits(0, size);
		}
	}

	public void Append1BitImmediate(Operand operand, byte shift = 0, long offset = 0)
	{
		AppendNBitImmediate(operand, 1, shift, offset);
	}

	public void Append2BitImmediate(Operand operand, byte shift = 0, long offset = 0)
	{
		AppendNBitImmediate(operand, 2, shift, offset);
	}

	public void Append3BitImmediate(Operand operand, byte shift = 0, long offset = 0)
	{
		AppendNBitImmediate(operand, 3, shift, offset);
	}

	public void Append4BitImmediate(Operand operand, byte shift = 0, long offset = 0)
	{
		AppendNBitImmediate(operand, 4, shift, offset);
	}

	public void Append5BitImmediate(Operand operand, byte shift = 0, long offset = 0)
	{
		AppendNBitImmediate(operand, 5, shift, offset);
	}

	public void Append6BitImmediate(Operand operand, byte shift = 0, long offset = 0)
	{
		AppendNBitImmediate(operand, 6, shift, offset);
	}

	public void Append7BitImmediate(Operand operand, byte shift = 0, long offset = 0)
	{
		AppendNBitImmediate(operand, 7, shift, offset);
	}

	public void Append8BitImmediate(Operand operand, byte shift = 0, long offset = 0)
	{
		AppendNBitImmediate(operand, 8, shift, offset);
	}

	public void Append9BitImmediate(Operand operand, byte shift = 0, long offset = 0)
	{
		AppendNBitImmediate(operand, 9, shift, offset);
	}

	public void Append12BitImmediate(Operand operand, byte shift = 0, long offset = 0)
	{
		AppendNBitImmediate(operand, 12, shift, offset);
	}

	public void Append16BitImmediate(Operand operand, byte shift = 0, long offset = 0)
	{
		AppendNBitImmediate(operand, 16, shift, offset);
	}

	public static bool IsLogicalImmediate32(uint value)
	{
		return TryEncodeLogicalImmediate(value, 32, out _, out _, out _);
	}

	public static bool IsLogicalImmediateNot32(uint value)
	{
		return TryEncodeLogicalImmediate(~(ulong)value & uint.MaxValue, 32, out _, out _, out _);
	}

	public static bool IsLogicalImmediate64(ulong value)
	{
		return TryEncodeLogicalImmediate(value, 64, out _, out _, out _);
	}

	public static bool IsLogicalImmediateNot64(ulong value)
	{
		return TryEncodeLogicalImmediate(~value, 64, out _, out _, out _);
	}

	public void AppendLogicalImmediate32(Operand operand)
	{
		AppendLogicalImmediate(operand, 32, false);
	}

	public void AppendLogicalImmediate64(Operand operand)
	{
		AppendLogicalImmediate(operand, 64, false);
	}

	public void AppendLogicalImmediateNot32(Operand operand)
	{
		AppendLogicalImmediate(operand, 32, true);
	}

	public void AppendLogicalImmediateNot64(Operand operand)
	{
		AppendLogicalImmediate(operand, 64, true);
	}

	private void AppendLogicalImmediate(Operand operand, int width, bool invert)
	{
		var widthMask = width == 64 ? ulong.MaxValue : uint.MaxValue;
		var value = operand.ConstantUnsigned64 & widthMask;
		if (invert)
			value ^= widthMask;

		if (!TryEncodeLogicalImmediate(value, width, out var n, out var immr, out var imms))
			throw new CompilerException($"Invalid logical immediate: {operand}");

		Append1Bit(n);
		Append6Bits(immr);
		Append6Bits(imms);
	}

	private static bool TryEncodeLogicalImmediate(ulong value, int width, out uint n, out uint immr, out uint imms)
	{
		var widthMask = width == 64 ? ulong.MaxValue : uint.MaxValue;
		n = 0;
		immr = 0;
		imms = 0;

		if (value == 0 || value == widthMask)
			return false;

		for (var elementSize = 2; elementSize <= width; elementSize <<= 1)
		{
			var elementMask = elementSize == 64 ? ulong.MaxValue : (1UL << elementSize) - 1;
			var pattern = value & elementMask;
			var repeated = pattern;
			for (var position = elementSize; position < width; position += elementSize)
				repeated |= pattern << position;
			if (repeated != value)
				continue;

			for (var ones = 1; ones < elementSize; ones++)
			{
				var run = (1UL << ones) - 1;
				for (var rotation = 0; rotation < elementSize; rotation++)
				{
					var rotated = ((run >> rotation) | (run << (elementSize - rotation))) & elementMask;
					if (rotated != pattern)
						continue;

					n = width == 64 && elementSize == 64 ? 1u : 0u;
					immr = (uint)rotation;
					imms = (uint)((~(elementSize * 2 - 1) & 0x3F) | (ones - 1));
					return true;
				}
			}
		}

		return false;
	}

	public void AppendLSLImmediateR32(Operand operand)
	{
		Append6Bits((uint)((32 - operand.ConstantUnsigned64) & 31));
	}

	public void AppendLSLImmediateS32(Operand operand)
	{
		Append6Bits((uint)(31 - operand.ConstantUnsigned64));
	}

	public void AppendLSLImmediateR64(Operand operand)
	{
		Append6Bits((uint)((64 - operand.ConstantUnsigned64) & 63));
	}

	public void AppendLSLImmediateS64(Operand operand)
	{
		Append6Bits((uint)(63 - operand.ConstantUnsigned64));
	}

	public void Append24BitImmediate(Operand operand, byte shift = 0, long offset = 0)
	{
		AppendNBitImmediate(operand, 24, shift, offset);
	}

	public void Append32BitImmediate(Operand operand, byte shift = 0, long offset = 0)
	{
		AppendNBitImmediate(operand, 32, shift, offset);
	}

	public void EmitRelative24(int label)
	{
		var offset = Emitter.EmitRelative(label, Position, BitPosition, LabelPatchType.Patch_24Bits);
		AppendInteger24((uint)offset);
	}

	public void EmitRelative24x4(int label)
	{
		if (Size != 32 || BitCount != 8)
			throw new InvalidOperationException("ARM32 branch relocation must follow the opcode byte of a 32-bit instruction.");

		var offset = Emitter.EmitRelative(label, Emitter.CurrentPosition, BitPosition, LabelPatchType.Patch_24Bits_4x);
		AppendBits((uint)offset, 24);
	}

	public void EmitRelative26x4(int label)
	{
		var offset = Emitter.EmitRelative(label, Position, BitPosition, LabelPatchType.Patch_26Bits_4x);
		AppendBits((uint)offset, 26);
	}

	public void EmitRelative19x4(int label)
	{
		var offset = Emitter.EmitRelative(label, Position - 1, BitPosition, LabelPatchType.Patch_19Bits_4x);
		AppendBits((uint)offset, 19);
	}

	public void EmitRelative32(int label)
	{
		var offset = Emitter.EmitRelative(label, Position, BitPosition, LabelPatchType.Patch_32Bits);
		AppendInteger32((uint)offset);
	}

	public void EmitRelative24x4(Operand operand)
	{
		if (Size != 32 || BitCount != 8)
			throw new InvalidOperationException("ARM32 branch relocation must follow the opcode byte of a 32-bit instruction.");

		Emitter.EmitRelative24x4(operand);
		Append24Bits(0);
	}

	public void EmitRelative26x4(Operand operand)
	{
		if (Size != 32 || BitCount != 6)
			throw new InvalidOperationException("ARM64 branch relocation must follow the six opcode bits of a 32-bit instruction.");

		Emitter.EmitRelative26x4(operand);
		AppendBits(0, 26);
	}

	public void EmitRISCVBranch(int label, uint instruction)
	{
		RequireRISCV64WordStart();
		var position = Emitter.CurrentPosition;
		Emitter.EmitRelative(label, position, 0, LabelPatchType.Patch_RISCV64Branch);
		Append32Bits(instruction);
	}

	public void EmitRISCVBranch(Operand operand, uint instruction)
	{
		RequireRISCV64WordStart();
		Emitter.EmitRISCV64Branch(operand);
		Append32Bits(instruction);
	}

	public void EmitRISCVJump(int label, uint instruction)
	{
		RequireRISCV64WordStart();
		var position = Emitter.CurrentPosition;
		Emitter.EmitRelative(label, position, 0, LabelPatchType.Patch_RISCV64Jump);
		Append32Bits(instruction);
	}

	public void EmitRISCVJump(Operand operand, uint instruction)
	{
		RequireRISCV64WordStart();
		Emitter.EmitRISCV64Jump(operand);
		Append32Bits(instruction);
	}

	public void EmitRISCVUpperImmediate(Operand operand, uint instruction)
	{
		RequireRISCV64WordStart();
		Emitter.EmitRISCV64UpperImmediate(operand);
		Append32Bits(instruction);
	}

	public void EmitRISCVLowerImmediate(LinkerSymbol highPartSymbol, int highPartOffset, uint instruction, bool store = false)
	{
		RequireRISCV64WordStart();
		Emitter.EmitRISCV64LowerImmediate(highPartSymbol, highPartOffset, store);
		Append32Bits(instruction);
	}

	public void EmitRISCVAddress(int label, uint upperInstruction, uint lowerInstruction)
	{
		RequireRISCV64WordStart();
		Emitter.EmitRISCV64Address(label, upperInstruction, lowerInstruction);
	}

	public void EmitRISCVAddress(Operand operand, uint upperInstruction, uint lowerInstruction, bool store = false)
	{
		RequireRISCV64WordStart();
		Emitter.EmitRISCV64Address(operand, upperInstruction, lowerInstruction, store);
	}

	public void EmitRISCVCall(Operand operand)
	{
		RequireRISCV64WordStart();
		Emitter.EmitRISCV64Call(operand);
		Append32Bits(0x00000097);
		Append32Bits(0x000080E7);
	}

	private void RequireRISCV64WordStart()
	{
		if (Size != 32 || BitCount != 0)
			throw new InvalidOperationException("RISC-V patch sequences must start at a 32-bit instruction boundary.");
	}

	public void EmitRelative32(Operand operand)
	{
		Emitter.EmitRelative32(operand);
		Append32Bits(0);
	}

	public void EmitRelative64(Operand operand)
	{
		Emitter.EmitRelative64(operand);
		Append64Bits(0);
	}

	public void EmitForward32(int offset)
	{
		Emitter.EmitForwardLink32(offset);
		Append32Bits(0);
	}

	public void SuppressByte(byte supressByte)
	{
		SuppressFlag = true;
		SuppressValue = supressByte;
	}
}
