// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.MosaTypeSystem;

namespace Mosa.Compiler.Framework.Managers;

/// <summary>
/// Exception Handler Operand Manager
/// </summary>
/// <seealso cref="Mosa.Compiler.Framework.BaseTransformManager" />
public class ExceptionHandlerOperandManager : BaseTransformManager
{
	private IList<MosaExceptionHandler> ExceptionHandlers;
	private bool HasProtectedRegions;

	public override void Initialize(Compiler compiler)
	{
	}

	public override void Setup(MethodCompiler methodCompiler)
	{
		HasProtectedRegions = methodCompiler.HasProtectedRegions;
		ExceptionHandlers = HasProtectedRegions ? methodCompiler.Method.ExceptionHandlers : null;
	}

	public override void Reset()
	{
		HasProtectedRegions = false;
		ExceptionHandlers = null;
	}

	public bool IsWithinHandler(Operand operand)
	{
		if (!HasProtectedRegions || !operand.IsUsed)
			return false;

		foreach (var use in operand.Uses)
		{
			if (CheckBlockInHandler(use.Block))
				return true;
		}

		foreach (var def in operand.Definitions)
		{
			if (CheckBlockInHandler(def.Block))
				return true;
		}

		return false;
	}

	private bool CheckBlockInHandler(BasicBlock block)
	{
		// Generated blocks can be added or rewired after setup; their handler membership is not reliable.
		if (block.IsCompilerBlock || block.IsHandlerHeadBlock || block.IsTryHeadBlock)
			return true;

		foreach (var handler in ExceptionHandlers)
		{
			if (handler.IsLabelWithinHandler(block.Label) ||
				(handler.FilterStart.HasValue && block.Label >= handler.FilterStart.Value && block.Label < handler.HandlerStart))
				return true;
		}

		return false;
	}
}
