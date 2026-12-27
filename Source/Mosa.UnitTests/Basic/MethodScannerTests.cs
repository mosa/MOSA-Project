// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;

namespace Mosa.UnitTests.Basic;

public static class MethodScannerTests
{
	public interface IValue
	{
		int GetValue();
	}

	public interface IGenericValue<T>
	{
		int GetValue(T value);
	}

	public interface IDefaultValue
	{
		int GetValue()
		{
			return 113;
		}
	}

	public class DefaultValue : IDefaultValue
	{
	}

	public interface IGenericMethodValue
	{
		T Echo<T>(T value);
	}

	public class GenericMethodValue : IGenericMethodValue
	{
		public T Echo<T>(T value) => value;
	}

	public class Base : IValue
	{
		public virtual int GetValue() => 11;
	}

	public class Derived : Base
	{
		public override int GetValue() => 29;
	}

	public class ExplicitBase : IValue
	{
		int IValue.GetValue() => 37;
	}

	public class ExplicitDerived : ExplicitBase
	{
		public int GetValue() => 67;
	}

	public class ExplicitReimplementation : ExplicitDerived, IValue
	{
		int IValue.GetValue() => 71;
	}

	public class ImplicitReimplementation : ExplicitDerived, IValue
	{
		public new int GetValue() => 73;
	}

	public class HiddenVirtual : Base
	{
		public new int GetValue() => 79;
	}

	public class NonVirtualBase : IValue
	{
		public int GetValue() => 83;
	}

	public class HiddenNonVirtual : NonVirtualBase
	{
		public new int GetValue() => 89;
	}

	public class GenericBase<T> : IValue
	{
		int IValue.GetValue() => 97;
	}

	public class GenericDerived : GenericBase<int>
	{
		public int GetValue() => 101;
	}

	public class GenericInterfaceBase<T> : IGenericValue<T>
	{
		int IGenericValue<T>.GetValue(T value) => 103;
	}

	public class GenericInterfaceDerived : GenericInterfaceBase<int>
	{
		public int GetValue(int value) => 107;
	}

	public class GenericInterfaceReimplementation : GenericInterfaceDerived, IGenericValue<int>
	{
		public new int GetValue(int value) => 109;
	}

	public struct BoxedValue : IValue
	{
		public int GetValue() => 43;
	}

	public class DynamicallyCreated
	{
		public DynamicallyCreated()
		{
		}
	}

	public static class Unused
	{
		public static int NeverCalled() => 59;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int CallVirtual(Base value) => value.GetValue();

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int CallInterface(IValue value) => value.GetValue();

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int CallGenericInterface(IGenericValue<int> value) => value.GetValue(1);

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int CallGenericMethodInterface(IGenericMethodValue value) => value.Echo(1);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int NestedInlineLeaf(int value) => value * 7 + 3;

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int NestedInlineWrapper(int value) => NestedInlineLeaf(value) + 5;

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static int CallNestedInline(int value) => NestedInlineWrapper(value);

	[MosaUnitTest]
	public static int VirtualOverride() => CallVirtual(new Derived());

	[MosaUnitTest]
	public static int InheritedInterface() => CallInterface(new Derived());

	[MosaUnitTest]
	public static int InheritedExplicitInterface() => CallInterface(new ExplicitDerived());

	[MosaUnitTest]
	public static int ExplicitInterfaceReimplementation() => CallInterface(new ExplicitReimplementation());

	[MosaUnitTest]
	public static int ImplicitInterfaceReimplementation() => CallInterface(new ImplicitReimplementation());

	[MosaUnitTest]
	public static int HiddenVirtualInterface() => CallInterface(new HiddenVirtual());

	[MosaUnitTest]
	public static int HiddenNonVirtualInterface() => CallInterface(new HiddenNonVirtual());

	[MosaUnitTest]
	public static int GenericInheritedExplicitInterface() => CallInterface(new GenericDerived());

	[MosaUnitTest]
	public static int GenericInterfaceInherited() => CallGenericInterface(new GenericInterfaceDerived());

	[MosaUnitTest]
	public static int GenericInterfaceReimplemented() => CallGenericInterface(new GenericInterfaceReimplementation());

	[MosaUnitTest]
	public static int GenericMethodInterface() => CallGenericMethodInterface(new GenericMethodValue());

	[MosaUnitTest]
	public static int BoxedInterface() => CallInterface(new BoxedValue());

	[MosaUnitTest(0)]
	[MosaUnitTest(17)]
	[MosaUnitTest(-19)]
	public static int NestedInlineCall(int value) => CallNestedInline(value);
}
