// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.MosaTypeSystem;

namespace Mosa.Compiler.Framework.Transforms.Runtime;

/// <summary>
/// MemorySet
/// </summary>
public sealed class MemorySet : BaseRuntimeTransform
{
	public static readonly MemorySet Instance = new();

	private MemorySet() : base(IR.MemorySet, TransformType.Manual | TransformType.Transform)
	{
	}

	public override void Transform(Context context, Transform transform)
	{
		var operands = context.GetOperands();

		if (operands.Count == 3 && IsResolvedConstant(operands[2]))
		{
			var name = operands[2].ConstantUnsigned64 switch
			{
				4 => "MemorySet_4",
				8 => "MemorySet_8",
				12 => "MemorySet_12",
				16 => "MemorySet_16",
				24 => "MemorySet_24",
				32 => "MemorySet_32",
				48 => "MemorySet_48",
				64 => "MemorySet_64",
				_ => null,
			};

			if (name != null && FindRuntimeMethod(transform, name) != null)
			{
				SetVMCall(transform, context, name, context.Result, new List<Operand> { operands[0], operands[1] });
				return;
			}
		}

		SetVMCall(transform, context, "MemorySet", context.Result, operands);
	}

	private static MosaMethod FindRuntimeMethod(Transform transform, string name)
	{
		return transform.Compiler.InternalRuntimeType.FindMethodByName(name)
			?? transform.Compiler.PlatformInternalRuntimeType.FindMethodByName(name);
	}
}
