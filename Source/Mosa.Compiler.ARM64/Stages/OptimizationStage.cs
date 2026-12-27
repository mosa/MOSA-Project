// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.ARM64.Transforms.Optimizations.Auto;
using Mosa.Compiler.ARM64.Transforms.Optimizations.Manual;

namespace Mosa.Compiler.ARM64.Stages;

/// <summary>
/// ARM64 Optimization Stage
/// </summary>
/// <seealso cref="Mosa.Compiler.Framework.Stages.BaseTransformStage" />
public sealed class OptimizationStage : Compiler.Framework.Stages.BaseTransformStage
{
	protected override bool AllowTransformHooks => true;

	public override string Name => "ARM64." + GetType().Name;

	public OptimizationStage()
		: base()
	{
		AddTranforms(AutoTransforms.List);
		AddTranforms(ManualTransforms.List);
		AddTranform(Add32ByZero.Instance);
		AddTranform(Add64ByZero.Instance);
		AddTranform(Sub32ByZero.Instance);
		AddTranform(Sub64ByZero.Instance);
		AddTranform(Mul32ByZero.Instance);
		AddTranform(Mul64ByZero.Instance);
		AddTranform(Mul32ByOne.Instance);
		AddTranform(Mul64ByOne.Instance);
		AddTranform(And32ByZero.Instance);
		AddTranform(And64ByZero.Instance);
		AddTranform(Or32ByZero.Instance);
		AddTranform(Or64ByZero.Instance);
		AddTranform(Xor32ByZero.Instance);
		AddTranform(Xor64ByZero.Instance);
		AddTranform(ShiftLeft32ByZero.Instance);
		AddTranform(ShiftLeft64ByZero.Instance);
		AddTranform(ShiftRight32ByZero.Instance);
		AddTranform(ShiftRight64ByZero.Instance);
		AddTranform(ArithShiftRight32ByZero.Instance);
		AddTranform(ArithShiftRight64ByZero.Instance);
		AddTranform(Mov32Coalescing.Instance);
		AddTranform(Mov64Coalescing.Instance);
		AddTranform(FMov32Coalescing.Instance);
		AddTranform(FMov64Coalescing.Instance);
		AddTranform(Mov32RedundantPair.Instance);
		AddTranform(Mov64RedundantPair.Instance);
		AddTranform(FMov32RedundantPair.Instance);
		AddTranform(FMov64RedundantPair.Instance);
		AddTranform(Add32Ordering.Instance);
		AddTranform(Add64Ordering.Instance);
		AddTranform(Mul32Ordering.Instance);
		AddTranform(Mul64Ordering.Instance);
		AddTranform(And32Ordering.Instance);
		AddTranform(And64Ordering.Instance);
		AddTranform(Or32Ordering.Instance);
		AddTranform(Or64Ordering.Instance);
		AddTranform(Xor32Ordering.Instance);
		AddTranform(Xor64Ordering.Instance);
		AddTranform(And32Not32Selection.Instance);
		AddTranform(And64Not64Selection.Instance);
		AddTranform(Mul32Mov32ByZero.Instance);
		AddTranform(Mul64Mov64ByZero.Instance);
		AddTranform(Mul32Mov32ByOne.Instance);
		AddTranform(Mul64Mov64ByOne.Instance);
	}
}
