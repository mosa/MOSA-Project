// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Runtime;

/// <summary>
/// Native offsets shared by exception dispatchers and funclet sequences.
/// </summary>
public static class ExceptionDispatchLayout
{
	public const int PointerCount = 8;
	public const int ScalarBytes = 16;

	public static int StackPointerOffset => 0;
	public static int FramePointerOffset(int pointerSize) => pointerSize;
	public static int LinkRegisterOffset(int pointerSize) => pointerSize * 2;
	public static int ProtectedFrameOffset(int pointerSize) => pointerSize * 3;
	public static int MethodOffset(int pointerSize) => pointerSize * 4;
	public static int CurrentRegionOffset(int pointerSize) => pointerSize * 5;
	public static int AcceptedRegionOffset(int pointerSize) => pointerSize * 6;
	public static int AcceptedFrameOffset(int pointerSize) => pointerSize * 7;
	public static int ScalarOffset(int pointerSize) => pointerSize * PointerCount;
	public static int ContextSlotOffset(int pointerSize) => ScalarOffset(pointerSize) + 4;
	public static int ObjectSlotOffset(int pointerSize) => ScalarOffset(pointerSize) + 12;
	public static int SavedExceptionOffset(int pointerSize) => ScalarOffset(pointerSize) + ScalarBytes;
	public static int SavedLeaveTargetOffset(int pointerSize) => SavedExceptionOffset(pointerSize) + pointerSize;
	public static int SavedLinkOffset(int pointerSize) => SavedLeaveTargetOffset(pointerSize) + pointerSize;
	public static int Size(int pointerSize) => SavedLinkOffset(pointerSize) + pointerSize;

	public const uint Search = 0;
	public const uint Unwind = 1;
	public const uint FilterActive = 2;
	public const uint CleanupActive = 4;
}
