// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common;
using Mosa.Compiler.Framework.Analysis;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.MosaTypeSystem;

namespace Mosa.Compiler.Framework.Stages;

public sealed class ProtectedRegionLayoutStage : BaseMethodCompilerStage
{
	#region Data Members

	private PatchType NativePatchType;

	private bool EmitBinary { get; set; }

	#endregion Data Members

	protected override void Initialize()
	{
		if (TypeLayout.NativePointerSize == 4)
			NativePatchType = PatchType.I32;
		else
			NativePatchType = PatchType.I64;
	}

	protected override void Setup()
	{
		EmitBinary = MosaSettings.EmitBinary;
	}

	protected override void Run()
	{
		if (!MethodCompiler.RequiresCILDecoding)
			return;

		if (MethodCompiler.IsMethodPlugged)
			return;

		if (!HasProtectedRegions)
			return;

		if (!EmitBinary)
			return;

		ProtectedRegion.FinalizeAll(BasicBlocks, MethodCompiler.ProtectedRegions);

		EmitProtectedRegionTable();
	}

	private void EmitProtectedRegionTable()
	{
		var trace = CreateTraceLog("Regions", 5);

		var protectedRegionTableSymbol = Linker.DefineSymbol(Metadata.ProtectedRegionTable + Method.FullName, SectionKind.ROData, Architecture.NativeAlignment, 0);
		var writer = new BinaryWriter(protectedRegionTableSymbol.Stream);

		var sectioncount = 0u;

		// 1. Number of Regions (filled in later)
		writer.Write(sectioncount, TypeLayout.NativePointerSize);

		var clauseIndex = 0u;

		foreach (var region in MethodCompiler.ProtectedRegions)
		{
			var handler = (uint)MethodCompiler.GetPosition(region.Handler.HandlerStart);
			var filter = region.Handler.FilterStart.HasValue
				? (uint)MethodCompiler.GetPosition(region.Handler.FilterStart.Value)
				: 0;
			var tryStart = (uint)MethodCompiler.GetPosition(region.Handler.TryStart);
			var tryEnd = (uint)MethodCompiler.GetPosition(region.Handler.TryEnd);
			var currentClauseIndex = clauseIndex++;
			var parentClauseIndex = region.Handler.ParentClauseIndex < 0 ? uint.MaxValue : (uint)region.Handler.ParentClauseIndex;

			trace?.Log($"Handler: {region.Handler.TryStart:X4} to {region.Handler.TryEnd:X4} Handler: {region.Handler.HandlerStart:X4} Offset: [{handler:X4}]");

			var sections = new List<Tuple<int, int>>();

			foreach (var block in region.HandlerBlocks)
			{
				// Check if block continues to exist
				if (!BasicBlocks.Contains(block))
					continue;

				var start = MethodCompiler.GetPosition(block.Label);
				var end = MethodCompiler.GetPosition(block.Label + 0x0F000000);

				trace?.Log($"   Block: {block} [{start}-{end}]");

				AddSection(sections, start, end);
			}

			foreach (var s in sections)
			{
				var start = s.Item1;
				var end = s.Item2;

				sectioncount++;

				var name = $"{Metadata.ProtectedRegionTable}{Method.FullName}${sectioncount}";
				var protectedRegionDefinition = CreateProtectedRegionDefinition(name, (uint)start, (uint)end, handler, filter, tryStart, tryEnd, currentClauseIndex, parentClauseIndex, region.Handler.ExceptionHandlerType, region.Handler.Type);
				Linker.Link(LinkType.AbsoluteAddress, NativePatchType, protectedRegionTableSymbol, writer.GetPosition(), protectedRegionDefinition, 0);
				writer.WriteZeroBytes(TypeLayout.NativePointerSize);

				trace?.Log($"     Section: [{start}-{end}]");
			}
		}

		// 1. Number of Regions (now put the real number)
		writer.SetPosition(0);
		writer.Write(sectioncount, TypeLayout.NativePointerSize);
	}

	private LinkerSymbol CreateProtectedRegionDefinition(string name, uint start, uint end, uint handler, uint filter, uint tryStart, uint tryEnd, uint clauseIndex, uint parentClauseIndex, ExceptionHandlerType handlerType, MosaType exceptionType)
	{
		// Emit parameter table
		var protectedRegionDefinitionSymbol = Linker.DefineSymbol(name, SectionKind.ROData, 0/*TypeLayout.NativePointerAlignment*/, 0);
		var writer1 = new BinaryWriter(protectedRegionDefinitionSymbol.Stream);

		// 1. Offset to start
		writer1.Write(start, TypeLayout.NativePointerSize);

		// 2. Offset to end
		writer1.Write(end, TypeLayout.NativePointerSize);

		// 3. Offset to handler
		writer1.Write(handler, TypeLayout.NativePointerSize);

		// 4. Handler type
		writer1.Write((uint)handlerType, TypeLayout.NativePointerSize);

		// 5. Exception object type or filter offset
		if (exceptionType != null && (handlerType == ExceptionHandlerType.Exception || handlerType == ExceptionHandlerType.Filter))
		{
			Linker.Link(LinkType.AbsoluteAddress, NativePatchType, protectedRegionDefinitionSymbol, writer1.GetPosition(), Metadata.TypeDefinition + exceptionType.FullName, 0);
			writer1.WriteZeroBytes(TypeLayout.NativePointerSize);
		}
		else
		{
			writer1.Write(0, TypeLayout.NativePointerSize);
		}

		// 6. Filter offset, or zero for non-filter clauses
		writer1.Write(handlerType == ExceptionHandlerType.Filter ? filter : 0, TypeLayout.NativePointerSize);

		// 7. Try region start
		writer1.Write(tryStart, TypeLayout.NativePointerSize);

		// 8. Try region end
		writer1.Write(tryEnd, TypeLayout.NativePointerSize);

		// 9. Clause order in the IL exception table
		writer1.Write(clauseIndex, TypeLayout.NativePointerSize);

		// 10. Parent clause in the IL exception table, or uint.MaxValue
		writer1.Write(parentClauseIndex, TypeLayout.NativePointerSize);

		// Return protectedRegionSymbol for linker usage
		return protectedRegionDefinitionSymbol;
	}

	private Tuple<int, int> FindConnectingSection(List<Tuple<int, int>> sections, int start, int end)
	{
		foreach (var section in sections)
		{
			if (section.Item1 == end || section.Item2 == start)
			{
				return section;
			}
		}

		return null;
	}

	private void AddSection(List<Tuple<int, int>> sections, int start, int end)
	{
		while (true)
		{
			var find = FindConnectingSection(sections, start, end);

			if (find == null)
			{
				sections.Add(new Tuple<int, int>(start, end));
				return;
			}

			sections.Remove(find);

			if (find.Item1 == end)
			{
				end = find.Item2;
			}
			else if (find.Item2 == start)
			{
				start = find.Item1;
			}
		}
	}
}
