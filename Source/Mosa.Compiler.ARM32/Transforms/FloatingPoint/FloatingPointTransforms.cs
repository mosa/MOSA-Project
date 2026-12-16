// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM32.Transforms.FloatingPoint;

/// <summary>
/// Floating Tweak Transformation List
/// </summary>
public static class FloatingPointTransforms
{
	public static readonly List<BaseTransform> List = new()
	{
		ConvertI64ToR8.Instance,
		ConvertU64ToR8.Instance,

		RemR4NotSupported.Instance,
		RemR8NotSupported.Instance,
	};
}
