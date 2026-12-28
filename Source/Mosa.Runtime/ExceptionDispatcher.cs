// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.Metadata;

namespace Mosa.Runtime;

/// <summary>
/// Performs the architecture-independent two-phase exception search and unwind.
/// </summary>
public static class ExceptionDispatcher
{
	public static void Dispatch(ExceptionDispatchPlatform platform, Pointer exceptionObject, Pointer initialStackFrame)
	{
		var exceptionType = new TypeDefinition(Internal.GetTypeDefinition(exceptionObject));
		var stackFrame = initialStackFrame;
		var hasActiveFilter = TryFindActiveFilter(platform, initialStackFrame, out var activeFilter, out var hasUnvalidatedFunclet);
		if (hasUnvalidatedFunclet)
			Internal.Fault(0XBAD00003);

		var boundaryFrame = hasActiveFilter ? activeFilter.BoundaryFrame : Pointer.Zero;
		var requiresTwoPhaseDispatch = false;

		for (var i = 0u; ; i++)
		{
			if (hasActiveFilter && stackFrame == boundaryFrame)
				break;

			var returnAddress = Internal.GetReturnAddressFromStackFrame(stackFrame);
			if (returnAddress.IsNull)
				break;

			var method = Internal.GetMethodDefinitionViaMethodExceptionLookup(returnAddress);
			if (!method.IsNull)
			{
				if (Internal.RequiresTwoPhaseDispatch(method))
				{
					requiresTwoPhaseDispatch = true;
					break;
				}

				// A typed legacy catch terminates the search before any outer
				// filter. Cleanup clauses must not stop the filter search.
				var region = Internal.GetProtectedRegionEntryByAddress(returnAddress - platform.CallSiteOffset, exceptionType, method);
				if (!region.IsNull && region.HandlerType == ExceptionHandlerType.Exception)
					break;
			}

			stackFrame = Internal.GetPreviousStackFrame(stackFrame);
		}

		if (!requiresTwoPhaseDispatch && !hasActiveFilter)
		{
			LegacyExceptionHandler(platform, exceptionObject, exceptionType, initialStackFrame, boundaryFrame);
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

			var returnAddress = Internal.GetReturnAddressFromStackFrame(stackFrame);
			if (returnAddress.IsNull)
				break;

			var method = Internal.GetMethodDefinitionViaMethodExceptionLookup(returnAddress);
			if (!method.IsNull)
			{
				var protectedFrame = Internal.GetPreviousStackFrame(stackFrame);
				var addressOffset = (uint)method.Method.GetOffset(returnAddress - platform.CallSiteOffset);
				if (SearchMethod(platform, method, protectedFrame, addressOffset,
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

			stackFrame = Internal.GetPreviousStackFrame(stackFrame);
		}

		stackFrame = initialStackFrame;
		for (var i = 0u; ; i++)
		{
			if (hasActiveFilter && stackFrame == boundaryFrame)
			{
				platform.ResumeExceptionFunclet(activeFilter.Context.Address, ExceptionDispatchLayout.FilterEscape);
				break;
			}

			var returnAddress = Internal.GetReturnAddressFromStackFrame(stackFrame);
			if (returnAddress.IsNull)
			{
				if (!handlerAccepted)
					platform.UnhandledException(exceptionObject, i, initialStackFrame);

				break;
			}

			var method = Internal.GetMethodDefinitionViaMethodExceptionLookup(returnAddress);
			if (!method.IsNull)
			{
				var protectedFrame = Internal.GetPreviousStackFrame(stackFrame);
				var addressOffset = (uint)method.Method.GetOffset(returnAddress - platform.CallSiteOffset);
				var isAcceptedFrame = handlerAccepted && stackFrame == accepted.StackFrame;

				UnwindMethod(platform, method, protectedFrame, addressOffset, exceptionObject,
					isAcceptedFrame ? accepted.Region : new ProtectedRegionDefinition(Pointer.Zero), ref context);

				if (isAcceptedFrame)
					break;
			}

			stackFrame = Internal.GetPreviousStackFrame(stackFrame);
		}

		if (handlerAccepted)
			JumpToHandler(platform, accepted.Method, accepted.ProtectedFrame, accepted.Region, exceptionObject);

		platform.UnhandledException(exceptionObject, 0, initialStackFrame);
		Internal.Fault(0XBAD00002);
	}

	private static void LegacyExceptionHandler(ExceptionDispatchPlatform platform, Pointer exceptionObject,
		TypeDefinition exceptionType, Pointer stackFrame, Pointer boundaryFrame)
	{
		for (var i = 0u; ; i++)
		{
			if (stackFrame.IsNull)
			{
				platform.UnhandledException(exceptionObject, i, stackFrame);
				Internal.Fault(0XBAD00002, i);
			}

			if (boundaryFrame != Pointer.Zero && stackFrame == boundaryFrame)
				return;

			var returnAddress = Internal.GetReturnAddressFromStackFrame(stackFrame);
			if (returnAddress.IsNull)
			{
				platform.UnhandledException(exceptionObject, i, stackFrame);
				Internal.Fault(0XBAD00002, i);
			}

			var method = Internal.GetMethodDefinitionViaMethodExceptionLookup(returnAddress);
			if (!method.IsNull)
			{
				var region = Internal.GetProtectedRegionEntryByAddress(returnAddress - platform.CallSiteOffset, exceptionType, method);
				if (!region.IsNull)
					JumpToHandler(platform, method, Internal.GetPreviousStackFrame(stackFrame), region, exceptionObject);
			}

			stackFrame = Internal.GetPreviousStackFrame(stackFrame);
		}
	}

	private static bool TryFindActiveFilter(ExceptionDispatchPlatform platform, Pointer initialStackFrame,
		out ActiveExceptionFilter active, out bool hasUnvalidatedFunclet)
	{
		active = new ActiveExceptionFilter();
		hasUnvalidatedFunclet = false;
		var stackFrame = initialStackFrame;

		for (var depth = 0u; depth < 1024 && !stackFrame.IsNull; depth++)
		{
			var returnAddress = Internal.GetReturnAddressFromStackFrame(stackFrame);
			if (returnAddress.IsNull)
			{
				stackFrame = Pointer.Zero;
				break;
			}

			var callAddress = returnAddress - platform.CallSiteOffset;
			var method = Internal.GetMethodDefinitionViaMethodExceptionLookup(callAddress);
			var protectedFrame = Internal.GetPreviousStackFrame(stackFrame);
			if (method.IsNull || protectedFrame.IsNull || method.ExceptionDispatchContextOffset == 0)
			{
				stackFrame = protectedFrame;
				continue;
			}

			var context = new ExceptionDispatchContext(protectedFrame.LoadPointer(method.ExceptionDispatchContextOffset));
			if (context.Address.IsNull || context.Method != method.Ptr || context.ProtectedFrame != protectedFrame)
			{
				stackFrame = protectedFrame;
				continue;
			}

			if ((context.Phase & ExceptionDispatchLayout.CleanupActive) != 0)
			{
				hasUnvalidatedFunclet = true;
				return false;
			}

			if ((context.Phase & ExceptionDispatchLayout.FilterActive) == 0)
			{
				stackFrame = protectedFrame;
				continue;
			}

			var region = new ProtectedRegionDefinition(context.CurrentRegion);
			if (region.IsNull || region.HandlerType != ExceptionHandlerType.Filter)
			{
				hasUnvalidatedFunclet = true;
				return false;
			}

			var addressOffset = (uint)method.Method.GetOffset(callAddress);
			var funclets = new ExceptionFuncletTable(method.ExceptionFuncletTable);
			if (funclets.IsNull || !funclets.Contains(region.ClauseIndex, addressOffset))
			{
				hasUnvalidatedFunclet = true;
				return false;
			}

			active.BoundaryFrame = stackFrame;
			active.Context = context;
			active.Region = region;
			active.IsValid = true;
			return true;
		}

		// Reaching the scan limit does not prove that a funclet is active.
		// Ordinary legacy dispatch must remain valid on deep stacks.
		hasUnvalidatedFunclet = false;
		return false;
	}

	private static bool SearchMethod(ExceptionDispatchPlatform platform, MethodDefinition method, Pointer protectedFrame,
		uint addressOffset, Pointer exceptionObject, TypeDefinition exceptionType, ref ExceptionDispatchContext context,
		out ProtectedRegionDefinition accepted)
	{
		context.ProtectedFrame = protectedFrame;
		context.Method = method.Ptr;
		context.AddressOffset = addressOffset;
		accepted = new ProtectedRegionDefinition(Pointer.Zero);

		var table = method.ProtectedRegionTable;
		var count = table.NumberOfRegions;
		var clauseCount = table.NumberOfClauses;

		for (var clause = 0u; clause < clauseCount; clause++)
		{
			var region = FindRegion(table, count, clause, addressOffset);
			if (region.IsNull)
				continue;

			if (region.HandlerType == ExceptionHandlerType.Exception && Internal.IsExceptionHandlerMatch(region, exceptionType))
			{
				accepted = region;
				return true;
			}

			if (region.HandlerType != ExceptionHandlerType.Filter || !Internal.IsExceptionHandlerMatch(region, exceptionType))
				continue;

			context.CurrentRegion = region.Ptr;
			context.Phase = ExceptionDispatchLayout.Search | ExceptionDispatchLayout.FilterActive;
			context.CompletionStatus = ExceptionDispatchLayout.FilterCompleted;
			var result = platform.CallExceptionFunclet(method.Method + region.FilterOffset, protectedFrame, ref context,
				method.ExceptionDispatchContextOffset, method.ExceptionDispatchObjectOffset, exceptionObject);
			context.Phase = ExceptionDispatchLayout.Search;

			if (context.CompletionStatus == ExceptionDispatchLayout.FilterEscape)
				continue;

			if (result != ExceptionDispatchLayout.FilterFalse)
			{
				accepted = region;
				return true;
			}
		}

		return false;
	}

	private static void UnwindMethod(ExceptionDispatchPlatform platform, MethodDefinition method, Pointer protectedFrame,
		uint addressOffset, Pointer exceptionObject, ProtectedRegionDefinition accepted, ref ExceptionDispatchContext context)
	{
		context.ProtectedFrame = protectedFrame;
		context.Method = method.Ptr;
		context.AddressOffset = addressOffset;
		context.AcceptedRegion = accepted.Ptr;
		context.Phase = ExceptionDispatchLayout.Unwind;

		var table = method.ProtectedRegionTable;
		var count = table.NumberOfRegions;
		var clauseCount = table.NumberOfClauses;

		for (var clause = 0u; clause < clauseCount; clause++)
		{
			var region = FindRegion(table, count, clause, addressOffset);
			if (region.IsNull || !Internal.IsExceptionCleanup(region))
				continue;

			if (!accepted.IsNull && !IsCleanupRequired(table, count, accepted, region))
				continue;

			context.CurrentRegion = region.Ptr;
			context.Phase = ExceptionDispatchLayout.Unwind | ExceptionDispatchLayout.CleanupActive;
			platform.CallExceptionFunclet(method.Method + region.HandlerOffset, protectedFrame, ref context,
				method.ExceptionDispatchContextOffset, method.ExceptionDispatchObjectOffset, exceptionObject);
			context.Phase = ExceptionDispatchLayout.Unwind;
		}
	}

	private static ProtectedRegionDefinition FindRegion(ProtectedRegionTable table, uint count, uint clause, uint addressOffset)
	{
		for (uint index = 0; index < count; index++)
		{
			var candidate = table.GetProtectedRegionDefinition(index);
			if (candidate.ClauseIndex == clause && Internal.IsOffsetWithinProtectedRegion(addressOffset, candidate))
				return candidate;
		}

		return new ProtectedRegionDefinition(Pointer.Zero);
	}

	private static bool IsCleanupRequired(ProtectedRegionTable table, uint count,
		ProtectedRegionDefinition accepted, ProtectedRegionDefinition region)
	{
		if (region.ClauseIndex == accepted.ClauseIndex)
			return false;

		if (region.TryStartOffset == accepted.TryStartOffset && region.TryEndOffset == accepted.TryEndOffset)
			return true;

		for (uint index = 0; index < count; index++)
		{
			var candidate = table.GetProtectedRegionDefinition(index);
			if (candidate.ClauseIndex != region.ClauseIndex)
				continue;

			var parentIndex = candidate.ParentClauseIndex;
			for (var depth = 0u; parentIndex != uint.MaxValue && depth < count; depth++)
			{
				if (parentIndex == accepted.ClauseIndex)
					return true;

				var found = false;
				for (uint parent = 0; parent < count; parent++)
				{
					var parentRegion = table.GetProtectedRegionDefinition(parent);
					if (parentRegion.ClauseIndex != parentIndex)
						continue;

					parentIndex = parentRegion.ParentClauseIndex;
					found = true;
					break;
				}

				if (!found)
					break;
			}
		}

		return false;
	}

	private static void JumpToHandler(ExceptionDispatchPlatform platform, MethodDefinition method, Pointer protectedFrame,
		ProtectedRegionDefinition accepted, Pointer exceptionObject)
	{
		var stackSize = method.StackSize & 0xFFFF;
		var newStack = protectedFrame - stackSize;
		platform.FrameJump(method.Method + accepted.HandlerOffset, newStack, protectedFrame, exceptionObject);
	}
}
