// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.MosaTypeSystem;

namespace Mosa.Compiler.Framework.CompilerStages;

/// <summary>
/// Emits method lookup table
/// </summary>
/// <seealso cref="Mosa.Compiler.Framework.BaseCompilerStage" />
public class MethodTableStage : BaseCompilerStage
{
	protected override void Finalization()
	{
		// Emit assembly list
		var methodLookupTable = Linker.DefineSymbol(Metadata.MethodLookupTable, SectionKind.ROData, TypeLayout.NativePointerAlignment, 0);
		var writer = new BinaryWriter(methodLookupTable.Stream);

		// 1. Number of methods
		var count = 0u;
		writer.Write(count, NativePointerSize);

		foreach (var module in TypeSystem.Modules)
		{
			foreach (var type in module.Types.Values)
			{
				if (type.IsModule)
					continue;

				if (!Compiler.MethodScanner.IsTypeAllocated(type))
					continue;

				var methodList = TypeLayout.GetMethodTable(type);

				if (methodList == null)
					continue;

				foreach (var method in methodList)
				{
					var targetMethodData = GetTargetMethodData(method);

					if (!targetMethodData.HasCode)
						continue;

					// 1. Pointer to Method
					Linker.Link(LinkType.AbsoluteAddress, NativePatchType, methodLookupTable, writer.GetPosition(), targetMethodData.Method.FullName, 0);
					writer.WriteZeroBytes(TypeLayout.NativePointerSize);

					// 2. Size of Method
					Linker.Link(LinkType.Size, NativePatchType, methodLookupTable, writer.GetPosition(), targetMethodData.Method.FullName, 0);
					writer.WriteZeroBytes(TypeLayout.NativePointerSize);

					// 3. Pointer to Method Definition
					Linker.Link(LinkType.AbsoluteAddress, NativePatchType, methodLookupTable, writer.GetPosition(), Metadata.MethodDefinition + method.FullName, 0);
					writer.WriteZeroBytes(TypeLayout.NativePointerSize);

					count++;
				}
			}
		}

		writer.SetPosition(0);
		writer.Write(count, NativePointerSize);

		EmitGCPollSiteTable();
	}

	private void EmitGCPollSiteTable()
	{
		var table = Linker.DefineSymbol(Metadata.GCPollSiteTable, SectionKind.ROData, TypeLayout.NativePointerAlignment, 0);
		var writer = new BinaryWriter(table.Stream);
		var count = 0u;
		writer.Write(count, NativePointerSize);

		foreach (var methodData in Compiler.CompilerData.MethodData)
		{
			if (!methodData.HasCode)
				continue;

			foreach (var site in methodData.SafePointEntries)
			{
				Linker.Link(LinkType.AbsoluteAddress, NativePatchType, table, writer.GetPosition(), methodData.Method.FullName, site.Offset);
				writer.WriteZeroBytes(NativePointerSize);
				count++;
			}
		}

		writer.SetPosition(0);
		writer.Write(count, NativePointerSize);
	}

	private MethodData GetTargetMethodData(MosaMethod method)
	{
		var methodData = Compiler.GetMethodData(method);

		if (methodData.ReplacedBy == null)
			return methodData;

		return Compiler.GetMethodData(methodData.ReplacedBy);
	}
}
