// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Stages;
using Mosa.Compiler.MosaTypeSystem;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

public sealed class CILReachabilityTests
{
	[Fact]
	public void DirectThrowDoesNotReachFollowingEndfilter()
	{
		var code = new[]
		{
			Instruction(0, CILOpCode.Newobj),
			Instruction(5, CILOpCode.Throw),
			Instruction(6, CILOpCode.Nop),
			Instruction(7, CILOpCode.Endfilter),
			Instruction(30, CILOpCode.Nop),
			Instruction(31, CILOpCode.Ret),
		};
		var handlers = new[]
		{
			new MosaExceptionHandler(ExceptionHandlerType.Filter, 20, 25, 30, 35, null, 0),
		};

		var reachable = CILReachability.FindReachableOffsets(code, handlers);

		Assert.Equal(new HashSet<int> { 0, 5, 30, 31 }, reachable);
	}

	[Fact]
	public void ConditionalAndSwitchBranchesIncludeTargetsAndFallthrough()
	{
		var code = new[]
		{
			Instruction(0, CILOpCode.Brtrue, 8),
			Instruction(5, CILOpCode.Nop),
			Instruction(6, CILOpCode.Br, 20),
			Instruction(8, CILOpCode.Switch, new[] { 15, 20 }),
			Instruction(15, CILOpCode.Nop),
			Instruction(16, CILOpCode.Ret),
			Instruction(20, CILOpCode.Ret),
			Instruction(25, CILOpCode.Nop),
		};

		var reachable = CILReachability.FindReachableOffsets(code, []);

		Assert.Equal(new HashSet<int> { 0, 5, 6, 8, 15, 16, 20 }, reachable);
		Assert.DoesNotContain(25, reachable);
	}

	[Fact]
	public void HandlerAndFilterEntriesAreReachableFromExceptionDispatch()
	{
		var code = new[]
		{
			Instruction(0, CILOpCode.Ret),
			Instruction(10, CILOpCode.Nop),
			Instruction(11, CILOpCode.Endfilter),
			Instruction(20, CILOpCode.Nop),
			Instruction(21, CILOpCode.Endfinally),
		};
		var handlers = new[]
		{
			new MosaExceptionHandler(ExceptionHandlerType.Filter, 30, 35, 40, 45, null, 10),
			new MosaExceptionHandler(ExceptionHandlerType.Finally, 50, 55, 20, 25, null, null),
		};

		var reachable = CILReachability.FindReachableOffsets(code, handlers);

		Assert.Equal(new HashSet<int> { 0, 10, 11, 20, 21 }, reachable);
	}

	[Fact]
	public void LeaveReachesTargetButNotFallthrough()
	{
		var code = new[]
		{
			Instruction(0, CILOpCode.Leave, 10),
			Instruction(5, CILOpCode.Nop),
			Instruction(10, CILOpCode.Ret),
		};

		var reachable = CILReachability.FindReachableOffsets(code, []);

		Assert.Equal(new HashSet<int> { 0, 10 }, reachable);
	}

	private static MosaInstruction Instruction(int offset, CILOpCode opcode, object operand = null)
	{
		return new MosaInstruction { Offset = offset, OpCode = (ushort)opcode, Operand = operand };
	}
}
