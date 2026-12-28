// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Runtime.CompilerServices;
using Mosa.Runtime.Metadata;

namespace Mosa.Runtime.x86;

public static unsafe class Internal
{
	[MethodImpl(MethodImplOptions.NoInlining)]
	public static void ExceptionHandler()
	{
		// capture this register immediately
		var exceptionObject = Intrinsic.GetExceptionRegister();
		var exceptionType = new TypeDefinition(Runtime.Internal.GetTypeDefinition(exceptionObject));
		var initialStackFrame = Runtime.Internal.GetStackFrame(1);
		var stackFrame = initialStackFrame;
		var hasActiveFilter = ExceptionDispatcher.TryFindActiveFilter(initialStackFrame, out var activeFilter, out var hasUnvalidatedFunclet);
		if (hasUnvalidatedFunclet)
			Runtime.Internal.Fault(0XBAD00003);

		var boundaryFrame = hasActiveFilter ? activeFilter.BoundaryFrame : Pointer.Zero;

		var requiresTwoPhaseDispatch = false;
		for (var i = 0u; ; i++)
		{
			if (hasActiveFilter && stackFrame == boundaryFrame)
				break;

			var returnAddress = Runtime.Internal.GetReturnAddressFromStackFrame(stackFrame);
			if (returnAddress.IsNull)
				break;

			var method = Runtime.Internal.GetMethodDefinitionViaMethodExceptionLookup(returnAddress);
			if (!method.IsNull)
			{
				if (Runtime.Internal.RequiresTwoPhaseDispatch(method))
				{
					requiresTwoPhaseDispatch = true;
					break;
				}

				// A typed legacy catch terminates the search before any outer
				// filter. Cleanup clauses must not stop the filter search.
				var region = Runtime.Internal.GetProtectedRegionEntryByAddress(returnAddress - 1, exceptionType, method);
				if (!region.IsNull && region.HandlerType == ExceptionHandlerType.Exception)
					break;
			}

			stackFrame = Runtime.Internal.GetPreviousStackFrame(stackFrame);
		}

		if (!requiresTwoPhaseDispatch && !hasActiveFilter)
		{
			LegacyExceptionHandler(exceptionObject, exceptionType, initialStackFrame, boundaryFrame);
			return;
		}

		var storage = new ExceptionDispatchContextStorage();
		var context = new ExceptionDispatchContext(Intrinsic.GetValueTypeAddress(ref storage));
		var accepted = new ExceptionDispatchState();
		var handlerAccepted = false;
		stackFrame = initialStackFrame;

		for (var i = 0u; ; i++)
		{
			if (hasActiveFilter && stackFrame == boundaryFrame)
				break;

			var returnAddress = Runtime.Internal.GetReturnAddressFromStackFrame(stackFrame);
			if (returnAddress.IsNull)
				break;

			var method = Runtime.Internal.GetMethodDefinitionViaMethodExceptionLookup(returnAddress);
			if (!method.IsNull)
			{
				var protectedFrame = Runtime.Internal.GetPreviousStackFrame(stackFrame);
				var addressOffset = (uint)method.Method.GetOffset(returnAddress - 1);
				if (ExceptionDispatcher.SearchMethod(method, protectedFrame, addressOffset,
					exceptionObject, exceptionType, ref context, out var region))
				{
					accepted.StackFrame = stackFrame;
					accepted.Method = method;
					accepted.Region = region;
					accepted.ProtectedFrame = protectedFrame;
					handlerAccepted = true;
					break;
				}
			}

			stackFrame = Runtime.Internal.GetPreviousStackFrame(stackFrame);
		}

		stackFrame = initialStackFrame;
		for (var i = 0u; ; i++)
		{
			if (hasActiveFilter && stackFrame == boundaryFrame)
			{
				Native.ResumeExceptionFunclet(activeFilter.Context.Address, ExceptionDispatchLayout.FilterEscape);

				break;
			}

			var returnAddress = Runtime.Internal.GetReturnAddressFromStackFrame(stackFrame);
			if (returnAddress.IsNull)
			{
				if (!handlerAccepted)
					Runtime.Internal.Fault(0XBAD00002, i);

				break;
			}

			var method = Runtime.Internal.GetMethodDefinitionViaMethodExceptionLookup(returnAddress);
			if (!method.IsNull)
			{
				var protectedFrame = Runtime.Internal.GetPreviousStackFrame(stackFrame);
				var addressOffset = (uint)method.Method.GetOffset(returnAddress - 1);
				var isAcceptedFrame = handlerAccepted && stackFrame == accepted.StackFrame;

				ExceptionDispatcher.UnwindMethod(method, protectedFrame, addressOffset, exceptionObject,
					isAcceptedFrame ? accepted.Region : new ProtectedRegionDefinition(Pointer.Zero), ref context);

				if (isAcceptedFrame)
					break;
			}

			stackFrame = Runtime.Internal.GetPreviousStackFrame(stackFrame);
		}

		if (handlerAccepted)
			ExceptionDispatcher.JumpToHandler(accepted.Method, accepted.ProtectedFrame, accepted.Region, exceptionObject);

		Runtime.Internal.Fault(0XBAD00002);
	}

	private static void LegacyExceptionHandler(Pointer exceptionObject, TypeDefinition exceptionType, Pointer stackFrame, Pointer boundaryFrame)
	{
		for (var i = 0u; ; i++)
		{
			if (stackFrame.IsNull)
				Runtime.Internal.Fault(0XBAD00002, i);

			if (boundaryFrame != Pointer.Zero && stackFrame == boundaryFrame)
				return;

			var returnAddress = Runtime.Internal.GetReturnAddressFromStackFrame(stackFrame);
			if (returnAddress.IsNull)
				Runtime.Internal.Fault(0XBAD00002, i);

			var methodDef = Runtime.Internal.GetMethodDefinitionViaMethodExceptionLookup(returnAddress);
			if (!methodDef.IsNull)
			{
				var protectedRegion = Runtime.Internal.GetProtectedRegionEntryByAddress(returnAddress - 1, exceptionType, methodDef);
				if (!protectedRegion.IsNull)
				{
					var jumpTarget = methodDef.Method + protectedRegion.HandlerOffset;
					var stackSize = methodDef.StackSize & 0xFFFF;
					var previousFrame = Runtime.Internal.GetPreviousStackFrame(stackFrame);
					var newStack = previousFrame - stackSize;
					Native.FrameJump(jumpTarget, newStack, previousFrame, exceptionObject.ToInt32());
				}
			}

			stackFrame = Runtime.Internal.GetPreviousStackFrame(stackFrame);
		}
	}

	public static void Anchor()
	{ }
}
