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
		if (initialStackFrame.IsNull)
		{
			Internal.NotifyUnhandledException(exceptionObject);
			platform.UnhandledException(exceptionObject, 0, initialStackFrame);
			return;
		}

		var stackBounds = StackBoundsSupport.GetBounds(initialStackFrame);
		var stackFrame = initialStackFrame;
		var hasActiveFilter = TryFindActiveFilter(platform, initialStackFrame, stackBounds, out var activeFilter, out var activeCleanup);
		var boundaryFrame = hasActiveFilter ? activeFilter.BoundaryFrame : Pointer.Zero;
		var abandonedCleanup = activeCleanup.IsValid ? activeCleanup.Region : new ProtectedRegionDefinition(Pointer.Zero);
		var abandonedCleanupFrame = activeCleanup.IsValid ? activeCleanup.Context.ProtectedFrame : Pointer.Zero;
		var storage = new ExceptionDispatchContextStorage();
		var context = new ExceptionDispatchContext(Intrinsic.GetValueTypeAddress(ref storage));
		var accepted = new ExceptionDispatchState();
		var handlerAccepted = false;
		stackFrame = initialStackFrame;

		for (var i = 0u; ; i++)
		{
			if (hasActiveFilter && stackFrame == boundaryFrame)
				break;

			var header = ReadFrame(stackFrame, stackFrame, stackBounds);
			if (header.Status == StackFrameReadStatus.Terminal || header.ReturnAddress == 0)
				break;

			var callAddress = new Pointer(header.ReturnAddress) - platform.CallSiteOffset;
			var method = Internal.GetMethodDefinitionViaMethodExceptionLookup(callAddress);
			if (!method.IsNull)
			{
				var protectedFrame = new Pointer(header.PreviousFrame);
				var addressOffset = (uint)method.Method.GetOffset(callAddress);
				if (SearchMethod(platform, method, protectedFrame, addressOffset,
					exceptionObject, exceptionType, ref context, out var region))
				{
					accepted.StackFrame = stackFrame;
					accepted.Method = method;
					accepted.Region = region;
					accepted.ProtectedFrame = protectedFrame;
					accepted.AddressOffset = addressOffset;
					handlerAccepted = true;
					break;
				}
			}

			stackFrame = new Pointer(header.PreviousFrame);
			if (stackFrame.IsNull)
				break;
		}

		var isLocalHandler = activeCleanup.IsValid && handlerAccepted && IsLocalHandler(accepted, activeCleanup.Context);
		if (activeCleanup.IsValid && !isLocalHandler)
			RestoreAbandonedCleanup(activeCleanup.Context);

		stackFrame = initialStackFrame;
		for (var i = 0u; ; i++)
		{
			if (hasActiveFilter && stackFrame == boundaryFrame)
			{
				platform.ResumeExceptionFunclet(activeFilter.Context.Address, ExceptionDispatchLayout.FilterEscape);
				break;
			}

			var header = ReadFrame(stackFrame, stackFrame, stackBounds);
			if (header.Status == StackFrameReadStatus.Terminal || header.ReturnAddress == 0)
			{
				if (!handlerAccepted)
				{
					Internal.NotifyUnhandledException(exceptionObject);
					platform.UnhandledException(exceptionObject, i, initialStackFrame);
				}

				break;
			}

			var returnAddress = new Pointer(header.ReturnAddress);
			var method = Internal.GetMethodDefinitionViaMethodExceptionLookup(returnAddress - platform.CallSiteOffset);
			if (!method.IsNull)
			{
				var protectedFrame = new Pointer(header.PreviousFrame);
				var addressOffset = (uint)method.Method.GetOffset(returnAddress - platform.CallSiteOffset);
				var isAcceptedFrame = handlerAccepted && stackFrame == accepted.StackFrame;

				UnwindMethod(platform, method, protectedFrame, addressOffset, exceptionObject,
					isAcceptedFrame ? accepted.Region : new ProtectedRegionDefinition(Pointer.Zero), ref context,
					protectedFrame == abandonedCleanupFrame ? abandonedCleanup : new ProtectedRegionDefinition(Pointer.Zero));

				if (isAcceptedFrame)
					break;
			}

			stackFrame = new Pointer(header.PreviousFrame);
			if (stackFrame.IsNull)
				break;
		}

		if (handlerAccepted)
			JumpToHandler(platform, accepted.Method, accepted.ProtectedFrame, accepted.Region, exceptionObject, isLocalHandler);

		Internal.NotifyUnhandledException(exceptionObject);
		platform.UnhandledException(exceptionObject, 0, initialStackFrame);
		Internal.Fault(0XBAD00002);
	}

	private static StackFrameHeader ReadFrame(Pointer stackFrame, Pointer minimumPreviousFrame, StackFrameBounds stackBounds)
	{
		var header = StackFrameWalker.Read(new NativeStackFrameWords(), stackFrame.ToUInt64(), (uint)Pointer.Size,
			stackBounds, minimumPreviousFrame.IsNull ? null : minimumPreviousFrame.ToUInt64());
		if (header.Status == StackFrameReadStatus.Invalid)
			Internal.Fault(0XBAD00003, stackFrame.ToUInt32());

		return header;
	}

	private static bool TryFindActiveFilter(ExceptionDispatchPlatform platform, Pointer initialStackFrame,
		StackFrameBounds stackBounds, out ActiveExceptionFilter active, out ActiveExceptionFilter activeCleanup)
	{
		active = new ActiveExceptionFilter();
		activeCleanup = new ActiveExceptionFilter();
		var stackFrame = initialStackFrame;
		if (TryFindDirectFunclet(platform, initialStackFrame, stackBounds, out activeCleanup))
			return false;

		while (!stackFrame.IsNull)
		{
			var header = ReadFrame(stackFrame, stackFrame, stackBounds);
			if (header.Status == StackFrameReadStatus.Terminal || header.ReturnAddress == 0)
				break;

			var callAddress = new Pointer(header.ReturnAddress) - platform.CallSiteOffset;
			var method = Internal.GetMethodDefinitionViaMethodExceptionLookup(callAddress);
			var protectedFrame = new Pointer(header.PreviousFrame);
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
				activeCleanup.BoundaryFrame = stackFrame;
				activeCleanup.Context = context;
				activeCleanup.Region = new ProtectedRegionDefinition(context.CurrentRegion);
				activeCleanup.IsValid = true;
				return false;
			}

			if ((context.Phase & ExceptionDispatchLayout.FilterActive) == 0)
			{
				stackFrame = protectedFrame;
				continue;
			}

			var region = new ProtectedRegionDefinition(context.CurrentRegion);
			if (region.IsNull || region.HandlerType != ExceptionHandlerType.Filter)
				return false;

			var addressOffset = (uint)method.Method.GetOffset(callAddress);
			var funclets = new ExceptionFuncletTable(method.ExceptionFuncletTable);
			if (funclets.IsNull || !funclets.Contains(region.ClauseIndex, addressOffset))
				return false;

			active.BoundaryFrame = stackFrame;
			active.Context = context;
			active.Region = region;
			active.IsValid = true;
			return true;
		}

		return false;
	}

	private static bool TryFindDirectFunclet(ExceptionDispatchPlatform platform, Pointer stackFrame,
		StackFrameBounds stackBounds, out ActiveExceptionFilter activeCleanup)
	{
		activeCleanup = new ActiveExceptionFilter();
		if (stackFrame.IsNull)
			return false;

		var header = ReadFrame(stackFrame, stackFrame, stackBounds);
		if (header.Status != StackFrameReadStatus.Valid || header.ReturnAddress == 0)
			return false;

		var method = Internal.GetMethodDefinitionViaMethodExceptionLookup(new Pointer(header.ReturnAddress) - platform.CallSiteOffset);
		var protectedFrame = new Pointer(header.PreviousFrame);
		if (method.IsNull || protectedFrame.IsNull || method.ExceptionDispatchContextOffset == 0)
			return false;

		var context = new ExceptionDispatchContext(protectedFrame.LoadPointer(method.ExceptionDispatchContextOffset));
		if (context.Address.IsNull || context.Method != method.Ptr || context.ProtectedFrame != protectedFrame)
			return false;

		if ((context.Phase & ExceptionDispatchLayout.CleanupActive) == 0)
			return false;

		activeCleanup.BoundaryFrame = stackFrame;
		activeCleanup.Context = context;
		activeCleanup.Region = new ProtectedRegionDefinition(context.CurrentRegion);
		activeCleanup.IsValid = true;
		return true;
	}

	private static bool IsLocalHandler(ExceptionDispatchState accepted, ExceptionDispatchContext cleanup)
	{
		if (accepted.Method.Ptr != cleanup.Method || accepted.ProtectedFrame != cleanup.ProtectedFrame)
			return false;

		var candidate = accepted.Region;
		var owner = new ProtectedRegionDefinition(cleanup.CurrentRegion);
		if (candidate.FuncletParentClauseIndex == owner.ClauseIndex)
			return true;

		var parentIndex = candidate.FuncletParentClauseIndex;
		var table = accepted.Method.ProtectedRegionTable;
		for (var depth = 0u; parentIndex != uint.MaxValue && depth < table.NumberOfClauses; depth++)
		{
			if (parentIndex == owner.ClauseIndex)
				return true;

			var found = false;
			for (uint index = 0; index < table.NumberOfRegions; index++)
			{
				var parent = table.GetProtectedRegionDefinition(index);
				if (parent.ClauseIndex != parentIndex)
					continue;

				parentIndex = parent.FuncletParentClauseIndex;
				found = true;
				break;
			}

			if (!found)
				break;
		}

		return false;
	}

	private static void RestoreAbandonedCleanup(ExceptionDispatchContext context)
	{
		var frame = context.ProtectedFrame;
		var previousContext = context.PreviousContext;
		var previousObject = context.PreviousObject;

		(frame + context.ContextSlotOffset).StorePointer(previousContext);
		(frame + context.ObjectSlotOffset).StorePointer(previousObject);
		context.Phase = (context.Phase & ~ExceptionDispatchLayout.CleanupActive) | ExceptionDispatchLayout.CleanupAbandoned;
		context.CompletionStatus = ExceptionDispatchLayout.CleanupEscape;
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
		uint addressOffset, Pointer exceptionObject, ProtectedRegionDefinition accepted, ref ExceptionDispatchContext context,
		ProtectedRegionDefinition abandonedCleanup)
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

			if (!abandonedCleanup.IsNull && region.ClauseIndex == abandonedCleanup.ClauseIndex)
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

					if (SameTry(parentRegion, accepted))
						return true;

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

	private static bool SameTry(ProtectedRegionDefinition left, ProtectedRegionDefinition right)
	{
		return left.TryStartOffset == right.TryStartOffset
			&& left.TryEndOffset == right.TryEndOffset;
	}

	private static void JumpToHandler(ExceptionDispatchPlatform platform, MethodDefinition method, Pointer protectedFrame,
		ProtectedRegionDefinition accepted, Pointer exceptionObject, bool isLocalHandler)
	{
		if (isLocalHandler)
		{
			platform.LocalHandlerJump(method.Method + accepted.HandlerOffset, protectedFrame, exceptionObject);
			return;
		}

		var stackSize = method.StackSize & 0xFFFF;
		var newStack = protectedFrame - stackSize;
		platform.FrameJump(method.Method + accepted.HandlerOffset, newStack, protectedFrame, exceptionObject);
	}
}
