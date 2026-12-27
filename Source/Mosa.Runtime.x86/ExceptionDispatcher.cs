// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Runtime.Metadata;

namespace Mosa.Runtime.x86;

internal static class ExceptionDispatcher
{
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

		for (var clause = 0u; clause < count; clause++)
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
			var result = Native.CallExceptionFunclet(method.Method + region.FilterOffset, protectedFrame, ref context,
				method.ExceptionDispatchContextOffset, method.ExceptionDispatchObjectOffset, exceptionObject);
			context.Phase = ExceptionDispatchLayout.Search;

			if (result != 0)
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

		for (var clause = 0u; clause < count; clause++)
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
