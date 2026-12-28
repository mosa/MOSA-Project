// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.Metadata;

namespace Mosa.Runtime.x86;

internal static class ExceptionDispatcher
{
	public static bool TryFindActiveFilter(Pointer initialStackFrame, out ActiveExceptionFilter active, out bool hasUnvalidatedFunclet)
	{
		active = new ActiveExceptionFilter();
		hasUnvalidatedFunclet = false;
		var stackFrame = initialStackFrame;
		var scanExhausted = false;

		for (var depth = 0u; depth < 1024 && !stackFrame.IsNull; depth++)
		{
			var returnAddress = Runtime.Internal.GetReturnAddressFromStackFrame(stackFrame);
			if (returnAddress.IsNull)
			{
				stackFrame = Pointer.Zero;
				break;
			}

			var callAddress = returnAddress - 1;
			var method = Runtime.Internal.GetMethodDefinitionViaMethodExceptionLookup(callAddress);
			var protectedFrame = Runtime.Internal.GetPreviousStackFrame(stackFrame);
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
			if (region.IsNull || (region.HandlerType != ExceptionHandlerType.Filter && region.HandlerType != ExceptionHandlerType.Finally && region.HandlerType != ExceptionHandlerType.Fault))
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

			if (region.HandlerType != ExceptionHandlerType.Filter)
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

		scanExhausted = !stackFrame.IsNull;
		hasUnvalidatedFunclet = scanExhausted;
		return false;
	}

	public static bool SearchMethod(MethodDefinition method, Pointer protectedFrame, uint addressOffset,
		Pointer exceptionObject, TypeDefinition exceptionType, ref ExceptionDispatchContext context,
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
			var region = new ProtectedRegionDefinition(Pointer.Zero);
			for (uint index = 0; index < count; index++)
			{
				var candidate = table.GetProtectedRegionDefinition(index);
				if (candidate.ClauseIndex == clause
					&& Runtime.Internal.IsOffsetWithinProtectedRegion(addressOffset, candidate))
				{
					region = candidate;
					break;
				}
			}

			if (region.IsNull)
				continue;

			if (region.HandlerType == ExceptionHandlerType.Exception && Runtime.Internal.IsExceptionHandlerMatch(region, exceptionType))
			{
				accepted = region;
				return true;
			}

			if (region.HandlerType != ExceptionHandlerType.Filter || !Runtime.Internal.IsExceptionHandlerMatch(region, exceptionType))
				continue;

			context.CurrentRegion = region.Ptr;
			context.Phase = ExceptionDispatchLayout.Search | ExceptionDispatchLayout.FilterActive;
			context.CompletionStatus = ExceptionDispatchLayout.FilterCompleted;
			var result = Native.CallExceptionFunclet(method.Method + region.FilterOffset, protectedFrame, ref context,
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

	public static void UnwindMethod(MethodDefinition method, Pointer protectedFrame, uint addressOffset,
		Pointer exceptionObject, ProtectedRegionDefinition accepted, ref ExceptionDispatchContext context)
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
			var region = new ProtectedRegionDefinition(Pointer.Zero);
			for (uint index = 0; index < count; index++)
			{
				var candidate = table.GetProtectedRegionDefinition(index);
				if (candidate.ClauseIndex == clause
					&& Runtime.Internal.IsOffsetWithinProtectedRegion(addressOffset, candidate))
				{
					region = candidate;
					break;
				}
			}

			if (region.IsNull || !Runtime.Internal.IsExceptionCleanup(region))
				continue;

			if (!accepted.IsNull && !IsCleanupRequired(table, count, accepted, region))
				continue;

			context.CurrentRegion = region.Ptr;
			context.Phase = ExceptionDispatchLayout.Unwind | ExceptionDispatchLayout.CleanupActive;
			Native.CallExceptionFunclet(method.Method + region.HandlerOffset, protectedFrame, ref context,
				method.ExceptionDispatchContextOffset, method.ExceptionDispatchObjectOffset, exceptionObject);
			context.Phase = ExceptionDispatchLayout.Unwind;
		}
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

	public static void JumpToHandler(MethodDefinition method, Pointer protectedFrame,
		ProtectedRegionDefinition accepted, Pointer exceptionObject)
	{
		var stackSize = method.StackSize & 0xFFFF;
		var newStack = protectedFrame - stackSize;
		Native.FrameJump(method.Method + accepted.HandlerOffset, newStack, protectedFrame, exceptionObject.ToInt32());
	}
}
