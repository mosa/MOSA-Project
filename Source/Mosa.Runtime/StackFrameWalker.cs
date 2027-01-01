// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Runtime;

/// <summary>
/// Result of reading one native stack-frame header.
/// </summary>
public enum StackFrameReadStatus
{
	Valid,
	Terminal,
	Invalid,
}

/// <summary>
/// A validated native stack-frame header.
/// </summary>
public readonly struct StackFrameHeader
{
	public StackFrameHeader(StackFrameReadStatus status, ulong frame, ulong previousFrame, ulong returnAddress)
	{
		Status = status;
		Frame = frame;
		PreviousFrame = previousFrame;
		ReturnAddress = returnAddress;
	}

	public StackFrameReadStatus Status { get; }
	public ulong Frame { get; }
	public ulong PreviousFrame { get; }
	public ulong ReturnAddress { get; }
	public bool IsValid => Status == StackFrameReadStatus.Valid;
	public bool IsTerminal => Status == StackFrameReadStatus.Terminal;
}

/// <summary>
/// Address bounds optionally supplied by a stack owner.
/// </summary>
public readonly struct StackFrameBounds
{
	private readonly bool hasValue;

	public StackFrameBounds(ulong bottom, ulong top)
	{
		Bottom = bottom;
		Top = top;
		hasValue = true;
	}

	public ulong Bottom { get; }
	public ulong Top { get; }
	public bool IsKnown => hasValue;
	public bool IsValid => !hasValue || Top > Bottom;
	public static StackFrameBounds Unknown => new();
}

/// <summary>
/// Native-word access for stack-frame validation.
/// </summary>
public interface IStackFrameWords
{
	ulong Read(ulong address);
}

/// <summary>
/// Allocation-free validation shared by native exception frame walks.
/// </summary>
public static class StackFrameWalker
{
	public static StackFrameHeader Read<TWords>(TWords words, ulong frame, uint pointerSize,
		StackFrameBounds bounds, ulong? minimumPreviousFrame = null)
		where TWords : struct, IStackFrameWords
	{
		if (!IsHeaderReadable(frame, pointerSize, bounds))
			return Invalid(frame);

		var previousFrame = words.Read(frame);
		var returnAddress = words.Read(frame + pointerSize);
		if (returnAddress == 0)
			return new StackFrameHeader(StackFrameReadStatus.Terminal, frame, previousFrame, returnAddress);

		if (previousFrame != 0 && (!IsAligned(previousFrame, pointerSize)
			|| minimumPreviousFrame.HasValue && previousFrame <= minimumPreviousFrame.Value
			|| !IsHeaderReadable(previousFrame, pointerSize, bounds)))
			return Invalid(frame);

		return new StackFrameHeader(StackFrameReadStatus.Valid, frame, previousFrame, returnAddress);
	}

	public static bool IsHeaderReadable(ulong frame, uint pointerSize, StackFrameBounds bounds)
	{
		if ((pointerSize != 4 && pointerSize != 8) || frame < 0x1000 || !IsAligned(frame, pointerSize))
			return false;

		var headerSize = (ulong)pointerSize * 2;
		var maximumAddress = pointerSize == 4 ? uint.MaxValue : ulong.MaxValue;
		if (frame > maximumAddress - headerSize || !bounds.IsValid)
			return false;

		return !bounds.IsKnown || frame >= bounds.Bottom && frame + headerSize <= bounds.Top;
	}

	private static bool IsAligned(ulong address, uint pointerSize)
	{
		return pointerSize == 4 ? (address & 3) == 0 : pointerSize == 8 && (address & 7) == 0;
	}

	private static StackFrameHeader Invalid(ulong frame)
	{
		return new StackFrameHeader(StackFrameReadStatus.Invalid, frame, 0, 0);
	}
}
