// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM32.Instructions;
using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32;

public static partial class ARM32
{
	public static readonly BaseInstruction VSqrt = new VSqrt();
	public static readonly BaseInstruction OrrShiftedRegisterImmediate = new OrrShiftedRegisterImmediate();
}
