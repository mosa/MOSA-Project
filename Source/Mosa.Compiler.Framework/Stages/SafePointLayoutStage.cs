// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Compiler.Common;
using Mosa.Compiler.Framework.Linker;
using Mosa.Compiler.MosaTypeSystem;

namespace Mosa.Compiler.Framework.Stages;

/// <summary>
/// Emits the SafePoint Table and the GC Stack Data for each compiled method.
/// Must run after <see cref="CodeGenerationStage"/> so that instruction code offsets are available.
/// </summary>
public sealed class SafePointLayoutStage : BaseMethodCompilerStage
{
	private PatchType NativePatchType;

	protected override void Initialize()
	{
		NativePatchType = TypeLayout.NativePointerSize == 4 ? PatchType.I32 : PatchType.I64;
	}

	protected override void Run()
	{
		if (!HasCode)
			return;

		CollectSafePoints();

		CollectGCStackEntries();

		EmitSafePointTable();

		EmitGCStackData();

		EmitGCData();
	}

	#region SafePoint Collection

	private void CollectSafePoints()
	{
		MethodData.SafePointEntries.Clear();

		foreach (var block in BasicBlocks)
		{
			for (var node = block.BeforeLast; !node.IsBlockStartInstruction; node = node.Previous)
			{
				if (node.IsEmptyOrNop)
					continue;

				if (node.Instruction != IR.SafePoint)
					continue;

				MethodData.SafePointEntries.Add(new SafePointEntry
				{
					Offset = GetNextCodeOffset(node),
					RegisterBitmap = node.Operand1 == null ? 0u : node.Operand1.ConstantUnsigned32,
					TypeBitmap = node.Operand2 == null ? 0u : node.Operand2.ConstantUnsigned32,
				});

				break;
			}
		}
	}

	/// <summary>
	/// Returns the method-relative code offset of the first real instruction following <paramref name="node"/>.
	/// Because <see cref="IR.SafePoint"/> has <c>IgnoreDuringCodeGeneration = true</c> it emits no bytes; the
	/// effective safepoint address is therefore the address of the next emitted instruction.
	/// </summary>
	private static int GetNextCodeOffset(Node node)
	{
		for (var n = node.Next; n != null; n = n.Next)
		{
			if (n.IsBlockEndInstruction)
				return n.Offset;

			if (!n.IsEmptyOrNop && n.Instruction != null && !n.Instruction.IgnoreDuringCodeGeneration)
				return n.Offset;
		}

		return 0;
	}

	#endregion SafePoint Collection

	#region GC Stack Collection

	private const int MaxValueTypeDepth = 16;

	private sealed class StackSlot
	{
		public Operand Operand;
		public bool IsDirect = true;
		public int Start = -1;
		public int Last;
		public List<(int Offset, bool IsObject)> Words;
	}

	/// <summary>
	/// Builds the whole-method GC stack map.
	/// A slot holding a single reference that is only accessed directly (frame-relative load/store) is live from just
	/// after its first access to its last access, extended over any loop it touches. Slots that are address-taken or
	/// that are value types containing references are live from their first access to the end of the method.
	/// Parameters are live from method entry.
	/// </summary>
	private void CollectGCStackEntries()
	{
		MethodData.GCStackEntries.Clear();

		var slots = new Dictionary<Operand, StackSlot>();
		var blockSpans = new Dictionary<BasicBlock, (int Start, int End)>();
		var methodEnd = 0;

		foreach (var block in BasicBlocks)
		{
			var blockStart = GetNextCodeOffset(block.First);
			var blockEnd = blockStart;

			for (var node = block.AfterFirst; !node.IsBlockEndInstruction; node = node.Next)
			{
				if (node.IsEmptyOrNop || node.Instruction == null || node.Instruction.IgnoreDuringCodeGeneration)
					continue;

				blockEnd = node.Offset;
				methodEnd = Math.Max(methodEnd, node.Offset + 1);

				for (var i = 0; i < node.OperandCount; i++)
				{
					var operand = node.GetOperand(i);

					if (operand == null || !operand.IsOnStack || !operand.IsResolved)
						continue;

					if (!slots.TryGetValue(operand, out var slot))
					{
						var words = GetReferenceWords(operand);

						if (words.Count == 0)
							continue;

						slot = new StackSlot { Operand = operand, Words = words };
						slots.Add(operand, slot);
					}

					if (slot.Start < 0)
						slot.Start = operand.IsParameter ? 0 : GetNextCodeOffset(node);

					slot.Last = Math.Max(slot.Last, node.Offset);

					if (!IsDirectFrameAccess(node, operand, i))
						slot.IsDirect = false;
				}
			}

			blockSpans[block] = (blockStart, blockEnd);
		}

		var loops = new List<(int Start, int End)>();

		foreach (var block in BasicBlocks)
		{
			var span = blockSpans[block];

			foreach (var next in block.NextBlocks)
			{
				if (blockSpans.TryGetValue(next, out var nextSpan) && nextSpan.Start <= span.End)
					loops.Add((nextSpan.Start, span.End));
			}
		}

		foreach (var slot in slots.Values)
		{
			var start = slot.Start;
			var end = methodEnd;

			if (slot.IsDirect)
				end = Math.Min(methodEnd, GCStackRangeCalculator.ExtendEndForLoops(start, slot.Last + 1, loops));

			if (end <= start)
				continue;

			foreach (var (offset, isObject) in slot.Words)
			{
				MethodData.GCStackEntries.Add(new GCStackEntry
				{
					StackOffset = (int)slot.Operand.Offset + offset,
					IsObject = isObject,
					Start = start,
					Length = end - start,
				});
			}
		}

		MethodData.GCStackEntries.Sort((a, b) => a.StackOffset != b.StackOffset ? a.StackOffset.CompareTo(b.StackOffset) : a.Start.CompareTo(b.Start));
	}

	/// <summary>
	/// True when the node reads or writes the whole slot directly through the stack frame register (as opposed to
	/// taking the slot's address). Only single-reference slots can be tracked this precisely.
	/// </summary>
	private bool IsDirectFrameAccess(Node node, Operand slotOperand, int operandIndex)
	{
		if (!node.Instruction.IsMemoryRead && !node.Instruction.IsMemoryWrite)
			return false;

		if (slotOperand.IsValueType || operandIndex != 1 || node.OperandCount < 2)
			return false;

		var frame = node.Operand1;

		return frame != null && frame.IsPhysicalRegister && frame.Register == Architecture.StackFrameRegister;
	}

	/// <summary>
	/// Returns the byte offsets (relative to the start of the slot) of every GC reference held by the slot.
	/// </summary>
	private List<(int Offset, bool IsObject)> GetReferenceWords(Operand operand)
	{
		var words = new List<(int Offset, bool IsObject)>();

		if (operand.IsObject)
			words.Add((0, true));
		else if (operand.IsManagedPointer)
			words.Add((0, false));
		else if (operand.IsValueType && operand.Type != null)
			AddValueTypeReferences(operand.Type, 0, words, 0);

		return words;
	}

	private void AddValueTypeReferences(MosaType type, int baseOffset, List<(int Offset, bool IsObject)> words, int depth)
	{
		if (depth > MaxValueTypeDepth || !type.IsUserValueType)
			return;

		foreach (var field in type.Fields)
		{
			if (field.IsStatic || field.FieldType == null)
				continue;

			var offset = baseOffset + (int)TypeLayout.GetFieldOffset(field);

			if (field.FieldType.IsReferenceType)
				words.Add((offset, true));
			else if (field.FieldType.IsManagedPointer)
				words.Add((offset, false));
			else if (field.FieldType.IsUserValueType)
				AddValueTypeReferences(field.FieldType, offset, words, depth + 1);
		}
	}

	#endregion GC Stack Collection

	#region Emission

	private void EmitSafePointTable()
	{
		var trace = CreateTraceLog("SafePoints", 5);

		var tableSymbol = Linker.DefineSymbol(
			Metadata.SafePointTable + Method.FullName,
			SectionKind.ROData,
			Architecture.NativeAlignment,
			0);

		var writer = new BinaryWriter(tableSymbol.Stream);

		// 1. Number of SafePoints
		writer.Write((uint)MethodData.SafePointEntries.Count, TypeLayout.NativePointerSize);

		trace?.Log($"SafePoint Table: {Method.FullName} ({MethodData.SafePointEntries.Count} entries)");

		foreach (var entry in MethodData.SafePointEntries)
		{
			// 2. Address Offset (method-relative, native pointer width)
			writer.Write((uint)entry.Offset, TypeLayout.NativePointerSize);

			// 3. Address Range (0 = single-address safepoint)
			writer.Write(0u, TypeLayout.NativePointerSize);

			// 4. CPU Registers Bitmap (32-bit)
			writer.Write(entry.RegisterBitmap);

			// 5. Type Bitmap (32-bit)
			writer.Write(entry.TypeBitmap);

			// 6. Breakpoint Indicator (0 = no breakpoint currently installed)
			writer.Write(0u);

			trace?.Log($"  Offset=0x{entry.Offset:X4}  RegBitmap=0b{Convert.ToString(entry.RegisterBitmap, 2).PadLeft(32, '0')}  TypeBitmap=0b{Convert.ToString(entry.TypeBitmap, 2).PadLeft(32, '0')}");
		}
	}

	private void EmitGCStackData()
	{
		if (MethodData.GCStackEntries.Count == 0)
			return;

		var trace = CreateTraceLog("GCStack", 5);

		var stackSymbol = Linker.DefineSymbol(
			Metadata.GCStackData + Method.FullName,
			SectionKind.ROData,
			Architecture.NativeAlignment,
			0);

		var writer = new BinaryWriter(stackSymbol.Stream);
		var size = TypeLayout.NativePointerSize;

		// 1. Number of GC Stack Entries
		writer.Write((uint)MethodData.GCStackEntries.Count, size);

		trace?.Log($"GC Stack Data: {Method.FullName} ({MethodData.GCStackEntries.Count} entries)");

		foreach (var entry in MethodData.GCStackEntries)
		{
			// 2. Stack Offset (signed, sign-extended to native pointer width)
			writer.Write((long)entry.StackOffset, size);

			// 3. Type (1 = object, 0 = managed pointer)
			writer.Write(entry.IsObject ? 1u : 0u, size);

			// 4. Number of Live Ranges
			writer.Write(1u, size);

			// 5. Address Offset (method-relative)
			writer.Write((uint)entry.Start, size);

			// 6. Address Range (length in bytes)
			writer.Write((uint)entry.Length, size);

			trace?.Log($"  StackOffset={entry.StackOffset}  IsObject={entry.IsObject}  Start=0x{entry.Start:X4}  Length={entry.Length}");
		}
	}

	private void EmitGCData()
	{
		var gcDataSymbol = Linker.DefineSymbol(
			Metadata.GCData + Method.FullName,
			SectionKind.ROData,
			Architecture.NativeAlignment,
			0);

		var writer = new BinaryWriter(gcDataSymbol.Stream);

		// 1. Pointer to SafePoint Table
		Linker.Link(LinkType.AbsoluteAddress, NativePatchType, gcDataSymbol, writer.GetPosition(),
			Metadata.SafePointTable + Method.FullName, 0);
		writer.WriteZeroBytes(TypeLayout.NativePointerSize);

		// 2. Pointer to Method GC Stack Data (null when the method has no stack roots)
		if (MethodData.GCStackEntries.Count != 0)
		{
			Linker.Link(LinkType.AbsoluteAddress, NativePatchType, gcDataSymbol, writer.GetPosition(),
				Metadata.GCStackData + Method.FullName, 0);
		}

		writer.WriteZeroBytes(TypeLayout.NativePointerSize);
	}

	#endregion Emission
}
