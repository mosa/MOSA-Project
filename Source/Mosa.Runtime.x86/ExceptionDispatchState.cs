// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.Metadata;

namespace Mosa.Runtime.x86;

internal struct ExceptionDispatchState
{
	public Pointer StackFrame;
	public MethodDefinition Method;
	public ProtectedRegionDefinition Region;
	public Pointer ProtectedFrame;
}
