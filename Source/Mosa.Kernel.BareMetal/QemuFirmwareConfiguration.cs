// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Text;

namespace Mosa.Kernel.BareMetal;

/// <summary>
/// Reads bounded data from QEMU's x86 fw_cfg byte interface.
/// </summary>
public static class QemuFirmwareConfiguration
{
	private const ushort ControlPort = 0x0510;
	private const ushort DataPort = 0x0511;
	private const ushort SignatureSelector = 0x0000;
	private const ushort ProcessorCountSelector = 0x0005;
	private const ushort MaximumProcessorCountSelector = 0x000F;
	private const ushort CommandLineSizeSelector = 0x0014;
	private const ushort CommandLineDataSelector = 0x0015;
	private const ushort Irq0OverrideSelector = 0x8002;
	private const uint MaximumCommandLineSize = 65536;

	public static bool TryGetMicrovmLegacyTimerProfile(out bool supported)
	{
		supported = false;
		if (!TryReadSignature())
			return false;
		var processors = ReadUInt16(ProcessorCountSelector);
		var maximumProcessors = ReadUInt16(MaximumProcessorCountSelector);
		var irq0Override = ReadUInt32(Irq0OverrideSelector);
		supported = processors == 1 && maximumProcessors == 1 && irq0Override == 1;
		return true;
	}

	public static string ReadKernelCommandLine()
	{
		if (!TryReadSignature())
			return null;

		var size = ReadUInt32(CommandLineSizeSelector);
		if (size == 0)
			return null;
		if (size > MaximumCommandLineSize)
			throw new InvalidOperationException("QEMU firmware command-line size is invalid");

		Select(CommandLineDataSelector);
		var builder = new StringBuilder();
		for (var index = 0u; index < size; index++)
		{
			var value = Platform.IO.In8(DataPort);
			if (value == 0)
				return builder.ToString();
			builder.Append((char)value);
		}

		throw new InvalidOperationException("QEMU firmware command line is not null-terminated");
	}

	private static bool TryReadSignature()
	{
		Select(SignatureSelector);
		return Platform.IO.In8(DataPort) == (byte)'Q' &&
			Platform.IO.In8(DataPort) == (byte)'E' &&
			Platform.IO.In8(DataPort) == (byte)'M' &&
			Platform.IO.In8(DataPort) == (byte)'U';
	}

	private static ushort ReadUInt16(ushort selector)
	{
		Select(selector);
		return (ushort)(Platform.IO.In8(DataPort) | (Platform.IO.In8(DataPort) << 8));
	}

	private static uint ReadUInt32(ushort selector)
	{
		Select(selector);
		return (uint)Platform.IO.In8(DataPort) |
			((uint)Platform.IO.In8(DataPort) << 8) |
			((uint)Platform.IO.In8(DataPort) << 16) |
			((uint)Platform.IO.In8(DataPort) << 24);
	}

	private static void Select(ushort selector)
	{
		// The combined x86 I/O region accepts a little-endian 16-bit selector.
		Platform.IO.Out16(ControlPort, selector);
	}
}
