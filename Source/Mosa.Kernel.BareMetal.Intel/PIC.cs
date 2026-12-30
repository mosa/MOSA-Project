// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Threading;

namespace Mosa.Kernel.BareMetal.Intel;

/// <summary>
/// Programmable Interrupt Controller (PIC)
/// </summary>
[Mosa.Runtime.NoSafePoint]
public static class PIC
{
	#region PIC Constants

	internal struct PICConstants
	{
		internal const byte ICW1_ICW4 = 0x01;
		internal const byte ICW1_SingleCascadeMode = 0x02;
		internal const byte ICW1_Interval4 = 0x04;
		internal const byte ICW1_LevelTriggeredEdgeMode = 0x08;
		internal const byte ICW1_Initialization = 0x10;
		internal const byte ICW2_MasterOffset = 0x20;
		internal const byte ICW2_SlaveOffset = 0x28;
		internal const byte ICW4_8086 = 0x01;
		internal const byte ICW4_AutoEndOfInterrupt = 0x02;
		internal const byte ICW4_BufferedSlaveMode = 0x08;
		internal const byte ICW4_BufferedMasterMode = 0x0C;
		internal const byte ICW4_SpecialFullyNested = 0x10;

		internal const byte PIC1_Command = 0x20;
		internal const byte PIC2_Command = 0xA0;
		internal const byte PIC1_Data = 0x21;
		internal const byte PIC2_Data = 0xA1;

		internal const byte EOI = 0x20;
	}

	#endregion PIC Constants

	private static int maskLock;

	public static void Setup()
	{
		Debug.WriteLineM1("D", "interrupt", "pic.setup.begin");

		byte masterMask = Platform.IO.In8(PICConstants.PIC1_Data);
		byte slaveMask = Platform.IO.In8(PICConstants.PIC2_Data);

		// ICW1 - Set Initialize Controller & Expect ICW4
		Platform.IO.Out8(PICConstants.PIC1_Command, PICConstants.ICW1_Initialization + PICConstants.ICW1_ICW4);

		// ICW2 - interrupt offset
		Platform.IO.Out8(PICConstants.PIC1_Data, PICConstants.ICW2_MasterOffset);

		// ICW3
		Platform.IO.Out8(PICConstants.PIC1_Data, 4);

		// ICW4 - Set 8086 Mode
		Platform.IO.Out8(PICConstants.PIC1_Data, PICConstants.ICW4_8086);

		// OCW1
		Platform.IO.Out8(PICConstants.PIC1_Data, masterMask);

		// ICW1 - Set Initialize Controller & Expect ICW4
		Platform.IO.Out8(PICConstants.PIC2_Command, PICConstants.ICW1_Initialization + PICConstants.ICW1_ICW4);

		// ICW2 - interrupt offset
		Platform.IO.Out8(PICConstants.PIC2_Data, PICConstants.ICW2_SlaveOffset);

		// ICW3
		Platform.IO.Out8(PICConstants.PIC2_Data, 2);

		// ICW4 - Set 8086 Mode
		Platform.IO.Out8(PICConstants.PIC2_Data, PICConstants.ICW4_8086);

		// OCW1
		Platform.IO.Out8(PICConstants.PIC2_Data, slaveMask);

		Debug.WriteLineM1("I", "interrupt", "pic.setup.complete");
	}

	public static void EnableIRQ(byte irq) => UpdateIRQMask(irq, false);

	public static void DisableIRQ(byte irq) => UpdateIRQMask(irq, true);

	public static bool TryMaskAll(out byte masterMask, out byte slaveMask)
	{
		var state = LockMasks();
		try
		{
			masterMask = Platform.IO.In8(PICConstants.PIC1_Data);
			slaveMask = Platform.IO.In8(PICConstants.PIC2_Data);
			Platform.IO.Out8(PICConstants.PIC1_Data, 0xFF);
			Platform.IO.Out8(PICConstants.PIC2_Data, 0xFF);
			return Platform.IO.In8(PICConstants.PIC1_Data) == 0xFF && Platform.IO.In8(PICConstants.PIC2_Data) == 0xFF;
		}
		finally
		{
			UnlockMasks(state);
		}
	}

	public static bool TryRestoreMasks(byte masterMask, byte slaveMask)
	{
		var state = LockMasks();
		try
		{
			Platform.IO.Out8(PICConstants.PIC2_Data, slaveMask);
			Platform.IO.Out8(PICConstants.PIC1_Data, masterMask);
			return Platform.IO.In8(PICConstants.PIC1_Data) == masterMask && Platform.IO.In8(PICConstants.PIC2_Data) == slaveMask;
		}
		finally
		{
			UnlockMasks(state);
		}
	}

	private static void UpdateIRQMask(byte irq, bool masked)
	{
		if (irq >= 16)
		{
			Debug.WriteLineM1("E", "interrupt", "pic.irq_unroutable", "irq", (ulong)irq);
			return;
		}

		var state = LockMasks();
		try
		{
			var port = irq < 8 ? PICConstants.PIC1_Data : PICConstants.PIC2_Data;
			var bit = (byte)(1 << (irq & 7));
			var mask = Platform.IO.In8(port);
			Platform.IO.Out8(port, masked ? (byte)(mask | bit) : (byte)(mask & ~bit));
			if (!masked && irq >= 8)
			{
				var masterMask = Platform.IO.In8(PICConstants.PIC1_Data);
				Platform.IO.Out8(PICConstants.PIC1_Data, (byte)(masterMask & ~(1 << 2)));
			}
		}
		finally
		{
			UnlockMasks(state);
		}
	}

	public static byte MaskIrq0()
	{
		var state = LockMasks();
		try
		{
			var mask = Platform.IO.In8(PICConstants.PIC1_Data);
			Platform.IO.Out8(PICConstants.PIC1_Data, (byte)(mask | 1));
			return mask;
		}
		finally
		{
			UnlockMasks(state);
		}
	}

	public static void RestoreIrq0Mask(byte mask)
	{
		var state = LockMasks();
		try
		{
			var current = Platform.IO.In8(PICConstants.PIC1_Data);
			Platform.IO.Out8(PICConstants.PIC1_Data, (byte)((current & ~1) | (mask & 1)));
		}
		finally
		{
			UnlockMasks(state);
		}
	}

	private static uint LockMasks()
	{
		var state = Platform.Interrupt.SaveAndDisable();
		while (Interlocked.CompareExchange(ref maskLock, 1, 0) != 0)
			Platform.Interrupt.ServicePendingShootdown();
		return state;
	}

	private static void UnlockMasks(uint state)
	{
		Interlocked.Exchange(ref maskLock, 0);
		Platform.Interrupt.Restore(state);
	}

	/// <summary>
	/// Sends the end of interrupt.
	/// </summary>
	/// <param name="irq">The irq.</param>
	public static void SendEndOfInterrupt(uint irq)
	{
		if (irq >= 40) // or untranslated IRQ >= 8
		{
			Platform.IO.Out8(PICConstants.PIC2_Command, PICConstants.EOI);
			DeferredIrqDiagnostics.RecordPicEoi(irq, true);
		}

		Platform.IO.Out8(PICConstants.PIC1_Command, PICConstants.EOI);
		DeferredIrqDiagnostics.RecordPicEoi(irq, false);
	}
}
