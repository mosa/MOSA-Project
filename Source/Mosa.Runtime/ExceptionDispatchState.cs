// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.Metadata;

namespace Mosa.Runtime;

public struct ExceptionDispatchState
{
	public Pointer StackFrame;
	public MethodDefinition Method;
	public ProtectedRegionDefinition Region;
	public Pointer ProtectedFrame;
	public uint AddressOffset;
}
