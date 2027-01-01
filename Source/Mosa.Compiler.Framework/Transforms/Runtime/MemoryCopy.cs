// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.MosaTypeSystem;

namespace Mosa.Compiler.Framework.Transforms.Runtime;

/// <summary>
/// MemoryCopy
/// </summary>
public sealed class MemoryCopy : BaseRuntimeTransform
{
	public static readonly MemoryCopy Instance = new();

	private MemoryCopy() : base(IR.MemoryCopy, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var operands = context.GetOperands();

		if (operands.Count == 3 && IsResolvedConstant(operands[2]))
		{
			var name = operands[2].ConstantUnsigned64 switch
			{
				4 => "MemoryCopy_4",
				8 => "MemoryCopy_8",
				12 => "MemoryCopy_12",
				16 => "MemoryCopy_16",
				24 => "MemoryCopy_24",
				32 => "MemoryCopy_32",
				48 => "MemoryCopy_48",
				64 => "MemoryCopy_64",
				_ => null,
			};

			if (name != null && FindRuntimeMethod(transform, name) != null)
			{
				SetVMCall(transform, context, name, context.Result, new List<Operand> { operands[0], operands[1] });
				return;
			}
		}

		SetVMCall(transform, context, "MemoryCopy", context.Result, operands);
	}

	private static MosaMethod FindRuntimeMethod(Transform transform, string name)
	{
		return transform.Compiler.InternalRuntimeType.FindMethodByName(name)
			?? transform.Compiler.PlatformInternalRuntimeType.FindMethodByName(name);
	}
}
