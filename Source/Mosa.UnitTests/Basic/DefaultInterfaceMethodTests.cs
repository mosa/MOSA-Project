// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.UnitTests.Basic;

public interface IDefaultA
{
	int A();

	int DefaultOnly()
	{
		return 11;
	}
}

public interface IDefaultB
{
	int B();
}

public interface IDefaultDerived : IDefaultB
{
	int DefaultOnly()
	{
		return 13;
	}
}

public interface IDefaultGeneric<T>
{
	T Get();

	int Describe()
	{
		return 17;
	}
}

public class DefaultImplicit : IDefaultA
{
	public int A()
	{
		return 1;
	}

	public int DefaultOnly()
	{
		return 2;
	}
}

public class DefaultOnly : IDefaultA
{
	public int A()
	{
		return 3;
	}
}

public class DefaultExplicit : IDefaultA
{
	public int A()
	{
		return 4;
	}

	int IDefaultA.DefaultOnly()
	{
		return 5;
	}
}

public class DefaultInherited : IDefaultDerived
{
	public int B()
	{
		return 6;
	}
}

public class DefaultGenericImpl : IDefaultGeneric<int>
{
	public int Get()
	{
		return 7;
	}
}

public struct DefaultStruct : IDefaultA
{
	public int A()
	{
		return 8;
	}
}

public static class DefaultInterfaceMethodTests
{
	[MosaUnitTest]
	public static int DefaultUsedWhenNotImplemented()
	{
		IDefaultA a = new DefaultOnly();
		return a.DefaultOnly();
	}

	[MosaUnitTest]
	public static int ImplicitImplementationBeatsDefault()
	{
		IDefaultA a = new DefaultImplicit();
		return a.DefaultOnly();
	}

	[MosaUnitTest]
	public static int ExplicitImplementationBeatsDefault()
	{
		IDefaultA a = new DefaultExplicit();
		return a.DefaultOnly();
	}

	[MosaUnitTest]
	public static int AbstractMemberStillDispatches()
	{
		IDefaultA a = new DefaultOnly();
		return a.A();
	}

	[MosaUnitTest]
	public static int DefaultOnDerivedInterface()
	{
		IDefaultDerived d = new DefaultInherited();
		return d.DefaultOnly();
	}

	[MosaUnitTest]
	public static int DefaultOnGenericInterface()
	{
		IDefaultGeneric<int> g = new DefaultGenericImpl();
		return g.Describe();
	}

	[MosaUnitTest]
	public static int DefaultThroughBaseClassReference()
	{
		DefaultOnly concrete = new DefaultOnly();
		IDefaultA a = concrete;
		return a.DefaultOnly();
	}

	[MosaUnitTest]
	public static int DefaultOnStruct()
	{
		IDefaultA a = new DefaultStruct();
		return a.DefaultOnly();
	}

	[MosaUnitTest]
	public static bool DefaultIsNotNull()
	{
		IDefaultA a = new DefaultOnly();
		return a != null;
	}
}
