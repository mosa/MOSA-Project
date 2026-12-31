// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Runtime.RISCV64;

/// <summary>
/// Defines the raw supervisor trap frame shared by the linker-emitted entry stub
/// and the managed interrupt dispatcher.
/// </summary>
public static class TrapFrame
{
	public const int Size = 560;
	public const int FrameOffsetFromStackPointer = Size + 16;
	public const int StackPointerOffset = 16;
	public const int Temporary0Offset = 40;
	public const int Temporary1Offset = 48;
	public const int ExceptionPCOffset = 256;
	public const int StatusOffset = 264;
	public const int CauseOffset = 272;
	public const int ValueOffset = 280;
	public const int FloatingPointControlOffset = 288;
	public const int FloatingPointOffset = 296;

	public static int RegisterOffset(int register)
	{
		if ((uint)register > 31 || register == 2)
			throw new System.ArgumentOutOfRangeException(nameof(register));
		return register * 8;
	}

	public static int FloatingPointRegisterOffset(int register)
	{
		if ((uint)register > 31)
			throw new System.ArgumentOutOfRangeException(nameof(register));
		return FloatingPointOffset + register * 8;
	}
}
