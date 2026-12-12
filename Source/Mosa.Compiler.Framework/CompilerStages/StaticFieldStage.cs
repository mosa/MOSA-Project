// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.MosaTypeSystem;

namespace Mosa.Compiler.Framework.CompilerStages;

/// <summary>
/// Emits metadata for assemblies and types
/// </summary>
/// <seealso cref="Mosa.Compiler.Framework.BaseCompilerStage" />
public sealed class StaticFieldStage : BaseCompilerStage
{
	protected override void Finalization()
	{
		var roots = new List<(string Symbol, int Offset, bool IsObject)>();

		foreach (var type in TypeSystem.AllTypes)
		{
			if (type.HasOpenGenericParams)
				continue;

			foreach (var field in type.Fields)
			{
				if (!field.IsStatic || field.HasOpenGenericParams)
					continue;

				if (!Compiler.MethodScanner.IsFieldAccessed(field))
					continue;

				var section = field.Data != null ? SectionKind.ROData : SectionKind.BSS;
				var size = TypeLayout.GetFieldSize(field);

				var symbol = Compiler.Linker.DefineSymbol(field.FullName, section, Architecture.NativeAlignment, size);

				if (field.Data != null)
				{
					symbol.Stream.Write(field.Data, 0, (int)size);
				}
				else
				{
					// Reference and managed pointer statics live in a separate pointer-sized symbol (see CILDecoderStage.GetStaticSymbol)
					var symbolName = field.FieldType.IsReferenceType || field.FieldType.IsManagedPointer
						? $"{Metadata.StaticSymbolPrefix}{field.DeclaringType}+{field.Name}"
						: field.FullName;

					if (symbolName != field.FullName)
						Compiler.Linker.DefineSymbol(symbolName, SectionKind.BSS, Architecture.NativeAlignment, Architecture.NativePointerSize);

					foreach (var (offset, isObject) in GCReferenceMap.GetReferenceWords(field.FieldType, TypeLayout))
					{
						roots.Add((symbolName, offset, isObject));
					}
				}
			}
		}

		EmitStaticRootTable(roots);
	}

	/// <summary>
	/// Emits the table of static GC roots: a count followed by (address, kind) pairs.
	/// Kind is 1 for an object reference and 0 for a managed pointer.
	/// </summary>
	private void EmitStaticRootTable(List<(string Symbol, int Offset, bool IsObject)> roots)
	{
		var table = Linker.DefineSymbol(Metadata.StaticRootTable, SectionKind.ROData, TypeLayout.NativePointerAlignment, 0);
		var writer = new BinaryWriter(table.Stream);

		// 1. Number of roots
		writer.Write((uint)roots.Count, NativePointerSize);

		foreach (var (symbol, offset, isObject) in roots)
		{
			// 2. Address of the root
			Linker.Link(LinkType.AbsoluteAddress, NativePatchType, table, writer.GetPosition(), symbol, offset);
			writer.WriteZeroBytes(NativePointerSize);

			// 3. Kind
			writer.Write(isObject ? 1u : 0u, NativePointerSize);
		}
	}
}
