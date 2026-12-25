// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework;

namespace Mosa.Compiler.ARM64.Transforms.RuntimeCall;

/// <summary>
/// RuntimeCall Transformation List
/// </summary>
public static class RuntimeCallTransforms
{
	public static readonly List<BaseTransform> List = new()
	{
		DivSigned32.Instance,
		DivSigned64.Instance,
		DivUnsigned32.Instance,
		DivUnsigned64.Instance,
		RemR4.Instance,
		RemR8.Instance,
		RemSigned32.Instance,
		RemSigned64.Instance,
		RemUnsigned32.Instance,
		RemUnsigned64.Instance,
	};
}
