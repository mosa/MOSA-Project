// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Runtime;

/// <summary>
/// Reads native words for validated exception stack-frame walks.
/// </summary>
public readonly struct NativeStackFrameWords : IStackFrameWords
{
	public ulong Read(ulong address) => new Pointer(address).LoadPointer().ToUInt64();
}
