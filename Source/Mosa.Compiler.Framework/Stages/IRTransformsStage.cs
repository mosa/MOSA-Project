// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Framework.Transforms.CheckedConversion;
using Mosa.Compiler.Framework.Transforms.Expand;

namespace Mosa.Compiler.Framework.Stages;

/// <summary>
///	IR Transform Stage
/// </summary>
public class IRTransformsStage : BaseTransformStage
{
	public IRTransformsStage()
		: base()
	{
		AddTranforms(IRTransforms.List);
		AddTranforms(CheckedConversionTransforms.List);
		AddTranforms([Transforms.Optimizations.Auto.Rewrite.NegR4.Instance, Transforms.Optimizations.Auto.Rewrite.NegR8.Instance]);
	}
}
