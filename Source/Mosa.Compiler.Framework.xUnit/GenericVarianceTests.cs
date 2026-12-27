// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Reflection;
using Mosa.Compiler.MosaTypeSystem;
using Xunit;

namespace Mosa.Compiler.Framework.xUnit;

/// <summary>
/// Unit tests for the variance-aware assignability rules in <see cref="GenericVariance" />.
/// </summary>
public class GenericVarianceTests
{
	#region Helpers

	private static MosaType CreateType(string @namespace, string name, MosaTypeCode typeCode = MosaTypeCode.ReferenceType)
	{
		var type = (MosaType)Activator.CreateInstance(typeof(MosaType), true);

		SetProperty(type, nameof(MosaType.Namespace), @namespace);
		SetProperty(type, "Name", name);
		SetProperty(type, nameof(MosaType.TypeCode), typeCode);

		return type;
	}

	private static MosaType CreateConstructed(MosaType definition, params MosaType[] arguments)
	{
		var type = CreateType(definition.Namespace, definition.Name, definition.TypeCode);

		var genericArguments = new GenericArgumentsCollection();
		genericArguments.AddRange(arguments);

		SetProperty(type, nameof(MosaType.ElementType), definition);
		SetProperty(type, nameof(MosaType.GenericArguments), genericArguments);
		SetProperty(type, nameof(MosaType.GenericParameterVariances), definition.GenericParameterVariances);

		return type;
	}

	private static MosaType CreateDefinition(string @namespace, string name, params MosaGenericParameterVariance[] variances)
	{
		var type = CreateType(@namespace, name);

		SetProperty(type, nameof(MosaType.GenericParameterVariances), new List<MosaGenericParameterVariance>(variances));

		return type;
	}

	private static void SetProperty(object target, string name, object value)
	{
		var property = target.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);

		Assert.NotNull(property);

		// MosaType exposes public properties with non-public setters.
		var setter = property.GetSetMethod(nonPublic: true);

		if (setter != null)
		{
			setter.Invoke(target, new[] { value });
			return;
		}

		// Some properties (for example Name, declared on MosaUnit) only expose an
		// auto-property backing field, which may live on a base type.
		var field = FindBackingField(target.GetType(), name);

		Assert.NotNull(field);

		field.SetValue(target, value);
	}

	private static FieldInfo FindBackingField(Type type, string name)
	{
		for (var current = type; current != null; current = current.BaseType)
		{
			var field = current.GetField($"<{name}>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);

			if (field != null)
				return field;
		}

		return null;
	}

	#endregion Helpers

	#region GetOpenGenericDefinition

	[Fact]
	public void GetOpenGenericDefinition_ReturnsElementTypeForConstructedType()
	{
		var definition = CreateDefinition("Test", "IEnumerable`1", MosaGenericParameterVariance.Covariant);
		var argument = CreateType("Test", "Object");
		var constructed = CreateConstructed(definition, argument);

		Assert.Same(definition, GenericVariance.GetOpenGenericDefinition(constructed));
	}

	[Fact]
	public void GetOpenGenericDefinition_ReturnsNullForNonGenericType()
	{
		var type = CreateType("Test", "Object");

		Assert.Null(GenericVariance.GetOpenGenericDefinition(type));
	}

	[Fact]
	public void GetOpenGenericDefinition_ReturnsNullForNull()
	{
		Assert.Null(GenericVariance.GetOpenGenericDefinition(null));
	}

	#endregion GetOpenGenericDefinition

	#region Covariance

	[Fact]
	public void Covariant_DerivedToBase_IsCompatible()
	{
		var definition = CreateDefinition("Test", "ICovariant`1", MosaGenericParameterVariance.Covariant);
		var baseType = CreateType("Test", "Base");
		var derivedType = CreateType("Test", "Derived");

		SetProperty(derivedType, nameof(MosaType.BaseType), baseType);

		var target = CreateConstructed(definition, baseType);
		var source = CreateConstructed(definition, derivedType);

		Assert.True(GenericVariance.IsVariantCompatible(target, source));
	}

	[Fact]
	public void Covariant_BaseToDerived_IsNotCompatible()
	{
		var definition = CreateDefinition("Test", "ICovariant`1", MosaGenericParameterVariance.Covariant);
		var baseType = CreateType("Test", "Base");
		var derivedType = CreateType("Test", "Derived");

		SetProperty(derivedType, nameof(MosaType.BaseType), baseType);

		var target = CreateConstructed(definition, derivedType);
		var source = CreateConstructed(definition, baseType);

		Assert.False(GenericVariance.IsVariantCompatible(target, source));
	}

	[Fact]
	public void Covariant_UnrelatedArguments_AreNotCompatible()
	{
		var definition = CreateDefinition("Test", "ICovariant`1", MosaGenericParameterVariance.Covariant);
		var first = CreateType("Test", "First");
		var second = CreateType("Test", "Second");

		var target = CreateConstructed(definition, first);
		var source = CreateConstructed(definition, second);

		Assert.False(GenericVariance.IsVariantCompatible(target, source));
	}

	[Fact]
	public void Covariant_ValueTypeArgument_IsNotCompatible()
	{
		var definition = CreateDefinition("Test", "ICovariant`1", MosaGenericParameterVariance.Covariant);
		var valueType = CreateType("Test", "Int32", MosaTypeCode.I4);

		var target = CreateConstructed(definition, valueType);
		var source = CreateConstructed(definition, valueType);

		// Variance conversions are only legal for reference type arguments.
		Assert.False(GenericVariance.IsVariantCompatible(target, source));
	}

	#endregion Covariance

	#region Contravariance

	[Fact]
	public void Contravariant_BaseToDerived_IsCompatible()
	{
		var definition = CreateDefinition("Test", "IContravariant`1", MosaGenericParameterVariance.Contravariant);
		var baseType = CreateType("Test", "Base");
		var derivedType = CreateType("Test", "Derived");

		SetProperty(derivedType, nameof(MosaType.BaseType), baseType);

		var target = CreateConstructed(definition, derivedType);
		var source = CreateConstructed(definition, baseType);

		Assert.True(GenericVariance.IsVariantCompatible(target, source));
	}

	[Fact]
	public void Contravariant_DerivedToBase_IsNotCompatible()
	{
		var definition = CreateDefinition("Test", "IContravariant`1", MosaGenericParameterVariance.Contravariant);
		var baseType = CreateType("Test", "Base");
		var derivedType = CreateType("Test", "Derived");

		SetProperty(derivedType, nameof(MosaType.BaseType), baseType);

		var target = CreateConstructed(definition, baseType);
		var source = CreateConstructed(definition, derivedType);

		Assert.False(GenericVariance.IsVariantCompatible(target, source));
	}

	#endregion Contravariance

	#region Invariance

	[Fact]
	public void Invariant_DifferentArguments_AreNotCompatible()
	{
		var definition = CreateDefinition("Test", "IList`1", MosaGenericParameterVariance.NonVariant);
		var baseType = CreateType("Test", "Base");
		var derivedType = CreateType("Test", "Derived");

		SetProperty(derivedType, nameof(MosaType.BaseType), baseType);

		var target = CreateConstructed(definition, baseType);
		var source = CreateConstructed(definition, derivedType);

		Assert.False(GenericVariance.IsVariantCompatible(target, source));
	}

	[Fact]
	public void Invariant_IdenticalArguments_AreCompatible()
	{
		var definition = CreateDefinition("Test", "IList`1", MosaGenericParameterVariance.NonVariant);
		var argument = CreateType("Test", "Object");

		var target = CreateConstructed(definition, argument);
		var source = CreateConstructed(definition, argument);

		Assert.True(GenericVariance.IsVariantCompatible(target, source));
	}

	#endregion Invariance

	#region Structural rules

	[Fact]
	public void DifferentOpenDefinitions_AreNotCompatible()
	{
		var first = CreateDefinition("Test", "IFirst`1", MosaGenericParameterVariance.Covariant);
		var second = CreateDefinition("Test", "ISecond`1", MosaGenericParameterVariance.Covariant);
		var argument = CreateType("Test", "Object");

		var target = CreateConstructed(first, argument);
		var source = CreateConstructed(second, argument);

		Assert.False(GenericVariance.IsVariantCompatible(target, source));
	}

	[Fact]
	public void DifferentArities_AreNotCompatible()
	{
		var definition = CreateDefinition("Test", "IFoo`1", MosaGenericParameterVariance.Covariant);
		var first = CreateType("Test", "First");
		var second = CreateType("Test", "Second");

		var target = CreateConstructed(definition, first);
		var source = CreateConstructed(definition, first, second);

		Assert.False(GenericVariance.IsVariantCompatible(target, source));
	}

	[Fact]
	public void NullOperands_AreNotCompatible()
	{
		var definition = CreateDefinition("Test", "ICovariant`1", MosaGenericParameterVariance.Covariant);
		var argument = CreateType("Test", "Object");
		var constructed = CreateConstructed(definition, argument);

		Assert.False(GenericVariance.IsVariantCompatible(null, constructed));
		Assert.False(GenericVariance.IsVariantCompatible(constructed, null));
		Assert.False(GenericVariance.IsVariantCompatible(null, null));
	}

	[Fact]
	public void NonGenericTypes_AreNotVariantCompatible()
	{
		var first = CreateType("Test", "First");
		var second = CreateType("Test", "Second");

		Assert.False(GenericVariance.IsVariantCompatible(first, second));
	}

	[Fact]
	public void NestedVariance_IsCompatible()
	{
		var inner = CreateDefinition("Test", "IInner`1", MosaGenericParameterVariance.Covariant);
		var outer = CreateDefinition("Test", "IOuter`1", MosaGenericParameterVariance.Covariant);

		var baseType = CreateType("Test", "Base");
		var derivedType = CreateType("Test", "Derived");

		SetProperty(derivedType, nameof(MosaType.BaseType), baseType);

		var target = CreateConstructed(outer, CreateConstructed(inner, baseType));
		var source = CreateConstructed(outer, CreateConstructed(inner, derivedType));

		Assert.True(GenericVariance.IsVariantCompatible(target, source));
	}

	#endregion Structural rules

	#region IsAssignableFrom

	[Fact]
	public void IsAssignableFrom_IdenticalTypes_ReturnsTrue()
	{
		var type = CreateType("Test", "Object");

		Assert.True(GenericVariance.IsAssignableFrom(type, type));
	}

	[Fact]
	public void IsAssignableFrom_BaseTypeChain_ReturnsTrue()
	{
		var baseType = CreateType("Test", "Base");
		var derivedType = CreateType("Test", "Derived");

		SetProperty(derivedType, nameof(MosaType.BaseType), baseType);

		Assert.True(GenericVariance.IsAssignableFrom(baseType, derivedType));
		Assert.False(GenericVariance.IsAssignableFrom(derivedType, baseType));
	}

	[Fact]
	public void IsAssignableFrom_ImplementedInterface_ReturnsTrue()
	{
		var interfaceType = CreateType("Test", "IFoo");
		var type = CreateType("Test", "Foo");

		SetProperty(type, nameof(MosaType.Interfaces), new List<MosaType> { interfaceType });

		Assert.True(GenericVariance.IsAssignableFrom(interfaceType, type));
	}

	[Fact]
	public void IsAssignableFrom_VariantInterface_ReturnsTrue()
	{
		var definition = CreateDefinition("Test", "ICovariant`1", MosaGenericParameterVariance.Covariant);
		var baseType = CreateType("Test", "Base");
		var derivedType = CreateType("Test", "Derived");

		SetProperty(derivedType, nameof(MosaType.BaseType), baseType);

		var target = CreateConstructed(definition, baseType);
		var declared = CreateConstructed(definition, derivedType);

		var type = CreateType("Test", "Foo");
		SetProperty(type, nameof(MosaType.Interfaces), new List<MosaType> { declared });

		Assert.True(GenericVariance.IsAssignableFrom(target, type));
	}

	[Fact]
	public void IsAssignableFrom_UnrelatedTypes_ReturnsFalse()
	{
		var first = CreateType("Test", "First");
		var second = CreateType("Test", "Second");

		Assert.False(GenericVariance.IsAssignableFrom(first, second));
	}

	[Fact]
	public void IsAssignableFrom_NullOperands_ReturnsFalse()
	{
		var type = CreateType("Test", "Object");

		Assert.False(GenericVariance.IsAssignableFrom(null, type));
		Assert.False(GenericVariance.IsAssignableFrom(type, null));
	}

	#endregion IsAssignableFrom
}
