// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Runtime;

/// <summary>
/// Supplies optional native stack bounds for validated exception frame walks.
/// </summary>
public static class StackBoundsSupport
{
	public static StackFrameBounds GetBounds(Pointer stackFrame) => StackFrameBounds.Unknown;
}
