// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.RISCV64;
using Xunit;

namespace Mosa.Compiler.RISCV64.xUnit;

public sealed class ThreadFrameLayoutTests
{
	[Fact]
	public void InitialFrame_MatchesManagedPrologueAndTrapAbi()
	{
		const ulong stackTop = 0x88000000;
		Assert.Equal(stackTop - (ulong)TrapFrame.StackTopReserveSize, ThreadFrameLayout.InitialStackPointer(stackTop));
		Assert.Equal(stackTop - (ulong)TrapFrame.StackTopReserveSize, ThreadFrameLayout.InitialFramePointer(stackTop));
		Assert.Equal(64, ThreadFrameLayout.EntryRegisterOffset);
		Assert.Equal(8, ThreadFrameLayout.TerminationRegisterOffset);
		Assert.Equal(0x120UL, ThreadFrameLayout.InitialStatus);
		Assert.Equal(0, (int)(ThreadFrameLayout.InitialFramePointer(stackTop) & 15));
	}
}
