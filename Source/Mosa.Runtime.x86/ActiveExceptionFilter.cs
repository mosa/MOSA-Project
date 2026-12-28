// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.Metadata;

namespace Mosa.Runtime.x86;

internal struct ActiveExceptionFilter
{
	public Pointer BoundaryFrame;
	public ExceptionDispatchContext Context;
	public ProtectedRegionDefinition Region;
	public bool IsValid;
}
