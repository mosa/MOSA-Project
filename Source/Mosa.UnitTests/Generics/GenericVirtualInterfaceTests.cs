// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.UnitTests.Generics;

public interface IGenericVirtual
{
	T Echo<T>(T value);

	int Describe();
}

public interface IGenericVirtualDefault
{
	T Echo<T>(T value)
	{
		return value;
	}
}

public class GenericVirtualImpl : IGenericVirtual
{
	public T Echo<T>(T value)
	{
		return value;
	}

	public int Describe()
	{
		return 31;
	}
}

public class GenericVirtualDefaultImpl : IGenericVirtualDefault
{
}

public class GenericVirtualExplicitImpl : IGenericVirtual
{
	T IGenericVirtual.Echo<T>(T value)
	{
		return value;
	}

	public int Describe()
	{
		return 32;
	}
}

public class GenericVirtualBase
{
	public T Echo<T>(T value)
	{
		return value;
	}
}

public class GenericVirtualInheritedImpl : GenericVirtualBase, IGenericVirtual
{
	public int Describe()
	{
		return 33;
	}
}

public interface IGenericVirtualDeclaringType<T>
{
	TResult Convert<TResult>(T value, TResult result);
}

public class GenericVirtualDeclaringTypeImpl<T> : IGenericVirtualDeclaringType<T>
{
	public TResult Convert<TResult>(T value, TResult result)
	{
		return result;
	}
}

public class GenericVirtualGenericBase<T> : IGenericVirtualDeclaringType<T>
{
	public TResult Convert<TResult>(T value, TResult result)
	{
		return result;
	}
}

public class GenericVirtualGenericDerived : GenericVirtualGenericBase<int>
{
}

public struct GenericVirtualConstrainedStruct : IGenericVirtual
{
	public T Echo<T>(T value)
	{
		return value;
	}

	public int Describe()
	{
		return 34;
	}
}

public class GenericVirtualCaller<T>
{
	public string CallOther(IGenericVirtualDeclaringType<int> value)
	{
		return value.Convert(1, "abc");
	}
}

public static class GenericVirtualInterfaceTests
{
	[MosaUnitTest]
	public static bool GenericVirtualMethodOnInterface()
	{
		IGenericVirtual g = new GenericVirtualImpl();

		return g.Echo(42) == 42;
	}

	[MosaUnitTest]
	public static bool GenericVirtualMethodWithString()
	{
		IGenericVirtual g = new GenericVirtualImpl();

		return g.Echo("abc") == "abc";
	}

	[MosaUnitTest]
	public static int NonGenericMemberOnSameInterface()
	{
		IGenericVirtual g = new GenericVirtualImpl();

		return g.Describe();
	}

	[MosaUnitTest]
	public static bool DefaultGenericVirtualMethod()
	{
		IGenericVirtualDefault g = new GenericVirtualDefaultImpl();

		return g.Echo(42) == 42;
	}

	[MosaUnitTest]
	public static bool ExplicitGenericVirtualMethod()
	{
		IGenericVirtual g = new GenericVirtualExplicitImpl();

		return g.Echo(42) == 42;
	}

	[MosaUnitTest]
	public static bool InheritedGenericVirtualMethod()
	{
		IGenericVirtual g = new GenericVirtualInheritedImpl();

		return g.Echo(42) == 42;
	}

	[MosaUnitTest]
	public static bool GenericVirtualMethodOnGenericDeclaringType()
	{
		IGenericVirtualDeclaringType<int> g = new GenericVirtualDeclaringTypeImpl<int>();

		return g.Convert(1, "abc") == "abc";
	}

	[MosaUnitTest]
	public static bool InheritedGenericVirtualMethodWithGenericBase()
	{
		IGenericVirtualDeclaringType<int> g = new GenericVirtualGenericDerived();

		return g.Convert(1, "abc") == "abc";
	}

	[MosaUnitTest]
	public static bool GenericVirtualMethodWithUnrelatedCallerType()
	{
		var caller = new GenericVirtualCaller<string>();
		IGenericVirtualDeclaringType<int> g = new GenericVirtualDeclaringTypeImpl<int>();

		return caller.CallOther(g) == "abc";
	}

	[MosaUnitTest]
	public static bool GenericVirtualMethodOnConstrainedStruct()
	{
		return EchoConstrained(new GenericVirtualConstrainedStruct(), 42) == 42;
	}

	private static T EchoConstrained<TImpl, T>(TImpl value, T argument)
		where TImpl : struct, IGenericVirtual
	{
		return value.Echo(argument);
	}
}
