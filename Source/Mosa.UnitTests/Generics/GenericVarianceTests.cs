// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;

namespace Mosa.UnitTests.Generics;

public interface ICovariant<out T>
{
	T Get();
}

public interface IContravariant<in T>
{
	int Accept(T value);
}

public class CovariantBase
{
	public virtual int Value => 1;
}

public class CovariantDerived : CovariantBase
{
	public override int Value => 2;
}

public class CovariantSource : ICovariant<CovariantDerived>
{
	private readonly CovariantDerived value = new CovariantDerived();

	public CovariantDerived Get() => value;
}

public class OtherCovariantSource : ICovariant<CovariantBase>
{
	private readonly CovariantBase value = new CovariantBase();

	public CovariantBase Get() => value;
}

public class ContravariantSink : IContravariant<CovariantBase>
{
	public int Accept(CovariantBase value) => value.Value;
}

public static class GenericVarianceTests
{
	#region Covariant interfaces

	[MosaUnitTest]
	public static bool CovariantInterfaceIsInstanceOfBase()
	{
		object o = new CovariantSource();

		return o is ICovariant<CovariantBase>;
	}

	[MosaUnitTest]
	public static bool CovariantInterfaceIsInstanceOfDerived()
	{
		object o = new CovariantSource();

		return o is ICovariant<CovariantDerived>;
	}

	[MosaUnitTest]
	public static bool CovariantInterfaceIsNotInstanceOfUnrelated()
	{
		object o = new CovariantSource();

		return o is ICovariant<string>;
	}

	[MosaUnitTest]
	public static bool CovariantInterfaceDispatchThroughBase()
	{
		ICovariant<CovariantBase> covariant = new CovariantSource();

		return covariant.Get().Value == 2;
	}

	[MosaUnitTest]
	public static bool CovariantInterfaceCastToBase()
	{
		object o = new CovariantSource();

		var covariant = (ICovariant<CovariantBase>)o;

		return covariant != null;
	}

	[MosaUnitTest]
	public static bool CovariantInterfaceCastToUnrelatedThrows()
	{
		object o = new CovariantSource();

		try
		{
			var covariant = (ICovariant<string>)o;
			return covariant == null;
		}
		catch (InvalidCastException)
		{
			return true;
		}
	}

	#endregion Covariant interfaces

	#region Contravariant interfaces

	[MosaUnitTest]
	public static bool ContravariantInterfaceIsInstanceOfDerived()
	{
		object o = new ContravariantSink();

		return o is IContravariant<CovariantDerived>;
	}

	[MosaUnitTest]
	public static bool ContravariantInterfaceIsInstanceOfBase()
	{
		object o = new ContravariantSink();

		return o is IContravariant<CovariantBase>;
	}

	[MosaUnitTest]
	public static bool ContravariantInterfaceIsNotInstanceOfUnrelated()
	{
		object o = new ContravariantSink();

		return o is IContravariant<string>;
	}

	[MosaUnitTest]
	public static bool ContravariantInterfaceDispatchThroughDerived()
	{
		IContravariant<CovariantDerived> contravariant = new ContravariantSink();

		return contravariant.Accept(new CovariantDerived()) == 2;
	}

	#endregion Contravariant interfaces

	#region Delegate variance

	[MosaUnitTest]
	public static bool CovariantDelegateReturn()
	{
		Func<CovariantDerived> derived = () => new CovariantDerived();
		Func<CovariantBase> baseDelegate = derived;

		return baseDelegate().Value == 2;
	}

	[MosaUnitTest]
	public static bool ContravariantDelegateParameter()
	{
		Action<CovariantBase> baseAction = value => { };
		Action<CovariantDerived> derivedAction = baseAction;

		derivedAction(new CovariantDerived());

		return true;
	}

	[MosaUnitTest]
	public static bool DelegateIsInstanceOfVariantDelegate()
	{
		object o = new Func<CovariantDerived>(() => new CovariantDerived());

		return o is Func<CovariantBase>;
	}

	[MosaUnitTest]
	public static bool DelegateIsNotInstanceOfUnrelatedDelegate()
	{
		object o = new Func<CovariantDerived>(() => new CovariantDerived());

		return o is Func<string>;
	}

	#endregion Delegate variance

	#region Array covariance

	[MosaUnitTest]
	public static bool ArrayCovarianceIsInstanceOfBaseArray()
	{
		object o = new CovariantDerived[2];

		return o is CovariantBase[];
	}

	[MosaUnitTest]
	public static bool ArrayCovarianceIsNotInstanceOfUnrelatedArray()
	{
		object o = new CovariantDerived[2];

		return o is string[];
	}

	[MosaUnitTest]
	public static bool ArrayCovarianceStoreDerived()
	{
		CovariantBase[] array = new CovariantDerived[2];
		array[0] = new CovariantDerived();

		return array[0].Value == 2;
	}

	[MosaUnitTest]
	public static bool ArrayCovarianceStoreBaseThrows()
	{
		CovariantBase[] array = new CovariantDerived[2];

		try
		{
			array[0] = new CovariantBase();
			return false;
		}
		catch (ArrayTypeMismatchException)
		{
			return true;
		}
	}

	[MosaUnitTest]
	public static bool ArrayStoreClassIntoInterfaceArray()
	{
		ICovariant<CovariantBase>[] array = new ICovariant<CovariantBase>[1];
		array[0] = new CovariantSource();

		return array[0].Get().Value == 2;
	}

	[MosaUnitTest]
	public static bool ArrayStoreClassIntoInterfaceArrayWithoutDispatch()
	{
		ICovariant<CovariantBase>[] array = new ICovariant<CovariantBase>[1];
		array[0] = new CovariantSource();

		return array[0] != null;
	}

	[MosaUnitTest]
	public static bool ArrayStoreMismatchIntoCovariantInterfaceArrayThrows()
	{
		ICovariant<CovariantBase>[] array = new ICovariant<CovariantDerived>[1];
		ICovariant<CovariantBase> value = new OtherCovariantSource();

		try
		{
			array[0] = value;
			return false;
		}
		catch (ArrayTypeMismatchException)
		{
			return true;
		}
	}

	#endregion Array covariance

	#region Invariance

	[MosaUnitTest]
	public static bool InvariantInterfaceIsNotVariant()
	{
		object o = new List<CovariantDerived>();

		// IList<T> is invariant, so IList<CovariantBase> must not match.
		return o is IList<CovariantBase>;
	}

	#endregion Invariance
}
