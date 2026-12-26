// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Compiler.MosaTypeSystem;

/// <summary>
/// The variance of a generic type parameter, as declared by the type's metadata.
/// </summary>
public enum MosaGenericParameterVariance
{
	/// <summary>
	/// The parameter is invariant; the type argument must match exactly.
	/// </summary>
	NonVariant = 0,

	/// <summary>
	/// The parameter is covariant (out); a more derived type argument is allowed.
	/// </summary>
	Covariant = 1,

	/// <summary>
	/// The parameter is contravariant (in); a less derived type argument is allowed.
	/// </summary>
	Contravariant = 2,
}
