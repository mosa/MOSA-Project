// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;

namespace Mosa.UnitTests.Basic;

public static class ARM32IndirectCallTests
{
	private abstract class Operation
	{
		public abstract int Evaluate(int value);
	}

	private sealed class AddOperation : Operation
	{
		public override int Evaluate(int value) => value + 17;
	}

	private sealed class XorOperation : Operation
	{
		public override int Evaluate(int value) => value ^ 0x1234;
	}

	[MosaUnitTest(0, 3, 5, 7)]
	[MosaUnitTest(1, -3, 12, 31)]
	public static int VirtualCallThenContinue(int kind, int value, int a, int b)
	{
		Operation operation = kind == 0 ? new AddOperation() : new XorOperation();
		return Call(operation, value, a, b);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int Call(Operation operation, int value, int a, int b)
	{
		var result = operation.Evaluate(value);
		return result + a * 3 + b * 5;
	}
}
