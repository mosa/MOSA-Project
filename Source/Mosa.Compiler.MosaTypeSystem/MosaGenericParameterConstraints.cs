// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.MosaTypeSystem;

/// <summary>
/// The special constraints declared for a generic type parameter, as recorded in metadata.
/// </summary>
[Flags]
public enum MosaGenericParameterConstraints
{
	/// <summary>
	/// No special constraint is declared.
	/// </summary>
	None = 0,

	/// <summary>
	/// The type argument must be a reference type (<c>where T : class</c>).
	/// </summary>
	ReferenceType = 1,

	/// <summary>
	/// The type argument must be a non-nullable value type (<c>where T : struct</c>).
	/// </summary>
	NotNullableValueType = 2,

	/// <summary>
	/// The type argument must have a public parameterless constructor (<c>where T : new()</c>).
	/// </summary>
	DefaultConstructor = 4,
}
