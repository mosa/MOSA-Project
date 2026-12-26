// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.MosaTypeSystem;

/// <summary>
/// Variance-aware assignability between constructed generic types.
/// </summary>
/// <remarks>
/// Variance conversions only apply to reference type arguments, and only along the
/// direction declared by each generic parameter. Invariant parameters require an exact
/// match. This type is intentionally free of compiler state so it can be unit tested in
/// isolation.
/// </remarks>
public static class GenericVariance
{
	/// <summary>
	/// Bounds the recursion for self-referential generic constructions.
	/// </summary>
	private const int MaxDepth = 100;

	/// <summary>
	/// Gets the open generic definition of a constructed type, or <c>null</c> when the
	/// type is not a constructed generic type.
	/// </summary>
	public static MosaType? GetOpenGenericDefinition(MosaType? type)
	{
		if (type == null || type.GenericArguments.Count == 0)
			return null;

		return type.ElementType ?? type;
	}

	/// <summary>
	/// Determines whether <paramref name="source" /> can be converted to
	/// <paramref name="target" /> using only the variance declared by the shared open
	/// generic definition.
	/// </summary>
	public static bool IsVariantCompatible(MosaType? target, MosaType? source)
	{
		return IsVariantCompatible(target, source, 0);
	}

	/// <summary>
	/// Determines whether a value of type <paramref name="source" /> can be used where
	/// <paramref name="target" /> is expected, allowing variance conversions on
	/// constructed generic interfaces.
	/// </summary>
	public static bool IsAssignableFrom(MosaType? target, MosaType? source)
	{
		return IsAssignableFrom(target, source, 0);
	}

	private static bool IsVariantCompatible(MosaType? target, MosaType? source, int depth)
	{
		if (target == null || source == null)
			return false;

		if (depth > MaxDepth)
			return false;

		if (target.GenericArguments.Count == 0 || target.GenericArguments.Count != source.GenericArguments.Count)
			return false;

		var targetDefinition = GetOpenGenericDefinition(target);
		var sourceDefinition = GetOpenGenericDefinition(source);

		if (targetDefinition == null || sourceDefinition == null)
			return false;

		if (!SignatureComparer.Equals(targetDefinition, sourceDefinition))
			return false;

		var variances = target.GenericParameterVariances;

		if (variances == null || variances.Count != target.GenericArguments.Count)
			return false;

		for (var i = 0; i < target.GenericArguments.Count; i++)
		{
			var targetArgument = target.GenericArguments[i];
			var sourceArgument = source.GenericArguments[i];

			switch (variances[i])
			{
				case MosaGenericParameterVariance.Covariant:
					if (!IsVariantArgument(targetArgument) || !IsVariantArgument(sourceArgument))
						return false;

					if (!IsAssignableFrom(targetArgument, sourceArgument, depth + 1))
						return false;

					break;

				case MosaGenericParameterVariance.Contravariant:
					if (!IsVariantArgument(targetArgument) || !IsVariantArgument(sourceArgument))
						return false;

					if (!IsAssignableFrom(sourceArgument, targetArgument, depth + 1))
						return false;

					break;

				default:
					if (!SignatureComparer.Equals(targetArgument, sourceArgument))
						return false;

					break;
			}
		}

		return true;
	}

	private static bool IsAssignableFrom(MosaType? target, MosaType? source, int depth)
	{
		if (target == null || source == null)
			return false;

		if (depth > MaxDepth)
			return false;

		if (SignatureComparer.Equals(target, source))
			return true;

		if (IsVariantCompatible(target, source, depth))
			return true;

		for (var current = source.BaseType; current != null; current = current.BaseType)
		{
			if (SignatureComparer.Equals(target, current))
				return true;
		}

		for (var current = source; current != null; current = current.BaseType)
		{
			foreach (var interfaceType in current.Interfaces)
			{
				if (SignatureComparer.Equals(target, interfaceType))
					return true;

				if (IsVariantCompatible(target, interfaceType, depth + 1))
					return true;
			}
		}

		return false;
	}

	/// <summary>
	/// Variance conversions are only legal for reference type arguments.
	/// </summary>
	private static bool IsVariantArgument(MosaType type)
	{
		return type.IsReferenceType && !type.HasOpenGenericParams;
	}
}
