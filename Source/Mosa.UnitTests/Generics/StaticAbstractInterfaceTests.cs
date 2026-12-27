// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.UnitTests.Generics;

public interface IStaticAdd<T>
{
	static abstract T Add(T left, T right);

	static abstract T Zero { get; }
}

public interface IStaticDescribe
{
	static abstract int Describe();
}

public struct StaticInt : IStaticAdd<int>, IStaticDescribe
{
	public static int Add(int left, int right)
	{
		return left + right;
	}

	public static int Zero => 0;

	public static int Describe()
	{
		return 23;
	}
}

public class StaticLong : IStaticAdd<long>
{
	public static long Add(long left, long right)
	{
		return left + right;
	}

	public static long Zero => 0;
}

public static class StaticAbstractInterfaceTests
{
	[MosaUnitTest]
	public static int StaticAbstractMethodOnStruct()
	{
		return StaticInt.Add(20, 22);
	}

	[MosaUnitTest]
	public static int StaticAbstractMethodOnClass()
	{
		return (int)StaticLong.Add(20, 22);
	}

	[MosaUnitTest]
	public static int StaticAbstractProperty()
	{
		return StaticInt.Zero;
	}

	[MosaUnitTest]
	public static int StaticAbstractOnSecondInterface()
	{
		return StaticInt.Describe();
	}

	[MosaUnitTest]
	public static bool StaticAbstractThroughGenericHelper()
	{
		return Add<int, StaticInt>(20, 22) == 42;
	}

	private static T Add<T, TImpl>(T left, T right)
		where TImpl : IStaticAdd<T>
	{
		return TImpl.Add(left, right);
	}
}
