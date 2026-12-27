// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.MosaTypeSystem;

/// <summary>
/// The constraints declared for a single generic type parameter.
/// </summary>
/// <remarks>
/// <see cref="Flags" /> carries the special constraints (<c>class</c>, <c>struct</c>, and
/// <c>new()</c>) and <see cref="Types" /> carries the type constraints
/// (<c>where T : IComparable&lt;T&gt;</c>). Both are recorded in declaration order so they can
/// be matched against a generic parameter's position.
/// </remarks>
public sealed class MosaGenericParameterConstraint
{
	private readonly List<MosaType> types;

	public MosaGenericParameterConstraint()
	{
		Types = (types = new List<MosaType>()).AsReadOnly();
	}

	public MosaGenericParameterConstraint(MosaGenericParameterConstraints flags)
		: this()
	{
		Flags = flags;
	}

	/// <summary>
	/// Gets the special constraints declared for the parameter.
	/// </summary>
	public MosaGenericParameterConstraints Flags { get; internal set; }

	/// <summary>
	/// Gets the type constraints declared for the parameter.
	/// </summary>
	public IList<MosaType> Types { get; }

	/// <summary>
	/// Gets the mutable type constraint list, used by the metadata loader.
	/// </summary>
	public List<MosaType> MutableTypes => types;

	/// <summary>
	/// Determines whether the parameter declares the specified special constraint.
	/// </summary>
	public bool HasFlag(MosaGenericParameterConstraints flag)
	{
		return (Flags & flag) != 0;
	}

	/// <summary>
	/// Creates a copy of this constraint.
	/// </summary>
	public MosaGenericParameterConstraint Clone()
	{
		var result = new MosaGenericParameterConstraint(Flags);
		result.types.AddRange(types);

		return result;
	}
}
