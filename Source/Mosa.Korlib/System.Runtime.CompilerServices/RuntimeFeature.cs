// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace System.Runtime.CompilerServices;

/// <summary>
/// Names the runtime features the compiler may assume are available.
/// </summary>
/// <remarks>
/// The presence of <see cref="DefaultImplementationsOfInterfaces" /> and
/// <see cref="VirtualStaticsInInterfaces" /> is what allows the C# compiler to emit default
/// interface implementations and static abstract/static virtual interface members. MOSA
/// supports both, so these constants must be declared for code that uses them to compile.
/// </remarks>
/// <remarks>
/// Only the features this work enables are declared. Declaring a feature the runtime does not
/// actually support would let the compiler emit code MOSA cannot execute.
/// </remarks>
public static class RuntimeFeature
{
	public const string DefaultImplementationsOfInterfaces = "DefaultImplementationsOfInterfaces";

	public const string VirtualStaticsInInterfaces = "VirtualStaticsInInterfaces";

	public static bool IsDynamicCodeCompiled => false;

	public static bool IsDynamicCodeSupported => false;

	public static bool IsSupported(string feature)
	{
		return feature is DefaultImplementationsOfInterfaces or VirtualStaticsInInterfaces;
	}
}
