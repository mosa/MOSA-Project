// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.DeviceSystem.HardwareAbstraction;

namespace Mosa.DeviceSystem.Framework.MMIO;

/// <summary>
/// Parses explicit VirtIO-MMIO inventory entries from a firmware kernel command line.
/// </summary>
public static class MMIOCommandLineInventory
{
	private const string Prefix = "virtio_mmio.device=";
	private const int MaximumDevices = 32;
	private const int MaximumCommandLineLength = 65536;

	public static IReadOnlyList<MMIODeviceConfiguration> Parse(string commandLine, bool polling = false)
	{
		var devices = new List<MMIODeviceConfiguration>();
		if (string.IsNullOrEmpty(commandLine))
			return devices;
		if (commandLine.Length > MaximumCommandLineLength)
			throw new ArgumentException("MMIO command line is too long", nameof(commandLine));

		var tokenStart = 0;
		var nextPlatformID = 0;
		while (tokenStart < commandLine.Length)
		{
			while (tokenStart < commandLine.Length && char.IsWhiteSpace(commandLine[tokenStart]))
				tokenStart++;
			if (tokenStart == commandLine.Length)
				break;

			var tokenEnd = tokenStart;
			while (tokenEnd < commandLine.Length && !char.IsWhiteSpace(commandLine[tokenEnd]))
				tokenEnd++;

			if (MatchesPrefix(commandLine, tokenStart, tokenEnd))
				ParseDevice(commandLine, tokenStart + Prefix.Length, tokenEnd, devices, polling, ref nextPlatformID);
			tokenStart = tokenEnd + 1;
		}

		return devices;
	}

	private static bool MatchesPrefix(string commandLine, int start, int end)
	{
		if (end - start < Prefix.Length)
			return false;
		for (var index = 0; index < Prefix.Length; index++)
			if (commandLine[start + index] != Prefix[index])
				return false;
		return true;
	}

	private static void ParseDevice(string commandLine, int start, int end, List<MMIODeviceConfiguration> devices, bool polling, ref int nextPlatformID)
	{
		if (devices.Count == MaximumDevices)
			throw new ArgumentException("Too many MMIO inventory entries", nameof(commandLine));

		var at = -1;
		var firstColon = -1;
		var secondColon = -1;
		for (var index = start; index < end; index++)
		{
			if (commandLine[index] == '@')
			{
				if (at >= 0)
					throw new ArgumentException("Invalid MMIO inventory entry", nameof(commandLine));
				at = index;
			}
			else if (commandLine[index] == ':')
			{
				if (firstColon < 0)
					firstColon = index;
				else if (secondColon < 0)
					secondColon = index;
				else
					throw new ArgumentException("Invalid MMIO inventory entry", nameof(commandLine));
			}
		}
		if (at <= start || firstColon <= at + 1 || firstColon == end - 1 || secondColon == firstColon + 1 || secondColon == end - 1)
			throw new ArgumentException("Invalid MMIO inventory entry", nameof(commandLine));

		var interruptEnd = secondColon < 0 ? end : secondColon;
		var size = ParseSize(commandLine, start, at);
		var address = ParseUInt64(commandLine, at + 1, firstColon, 0, "address");
		var interrupt = ParseUInt64(commandLine, firstColon + 1, interruptEnd, 10, "interrupt");
		var parsedID = secondColon < 0 ? (ulong)nextPlatformID : ParseUInt64(commandLine, secondColon + 1, end, 10, "device ID");
		if (parsedID >= int.MaxValue)
			throw new ArgumentException("MMIO platform device ID is invalid", nameof(commandLine));
		var id = (int)parsedID;
		if (size == 0 || size > uint.MaxValue || address > ulong.MaxValue - (size - 1) || interrupt == 0 || interrupt > byte.MaxValue)
			throw new ArgumentException("MMIO inventory range or interrupt is invalid", nameof(commandLine));

		var inventoryID = "virtio-mmio-" + devices.Count;
		var endAddress = address + size - 1;
		for (var other = 0; other < devices.Count; other++)
		{
			var existing = devices[other];
			var existingEnd = existing.PhysicalBase + existing.Size - 1;
			if (address <= existingEnd && existing.PhysicalBase <= endAddress)
				throw new ArgumentException("Duplicate or overlapping MMIO inventory entry", nameof(commandLine));
			if (existing.PlatformDeviceID == id)
				throw new ArgumentException("Duplicate MMIO platform device ID", nameof(commandLine));
		}

		var descriptor = polling ? (InterruptDescriptor?)null : new InterruptDescriptor((uint)interrupt, InterruptTrigger.Level, InterruptPolarity.ActiveHigh);
		devices.Add(new MMIODeviceConfiguration(address, size, inventoryID, "kernel-command-line", descriptor, polling, id));
		nextPlatformID = id + 1;
	}

	private static ulong ParseSize(string value, int start, int end)
	{
		if (start >= end)
			throw new ArgumentException("Missing MMIO size");

		var multiplier = 1UL;
		var suffixLength = 0;
		var suffix = value[end - 1];
		var upperSuffix = suffix >= 'a' && suffix <= 'z' ? (char)(suffix - 'a' + 'A') : suffix;
		if (upperSuffix == 'K' || upperSuffix == 'M' || upperSuffix == 'G')
			suffixLength = 1;
		else if ((suffix == 'B' || suffix == 'b') && end - start >= 2)
		{
			var unit = value[end - 2];
			if (unit >= 'a' && unit <= 'z')
				unit = (char)(unit - 'a' + 'A');
			if (unit == 'K' || unit == 'M' || unit == 'G')
			{
				upperSuffix = unit;
				suffixLength = 2;
			}
			else if ((unit == 'I' || unit == 'i') && end - start >= 3)
			{
				unit = value[end - 3];
				if (unit >= 'a' && unit <= 'z')
					unit = (char)(unit - 'a' + 'A');
				if (unit != 'K' && unit != 'M' && unit != 'G')
					throw new ArgumentException("Invalid MMIO size suffix");
				upperSuffix = unit;
				suffixLength = 3;
			}
		}
		if (suffixLength != 0)
		{
			multiplier = upperSuffix == 'K' ? 1024UL : upperSuffix == 'M' ? 1024UL * 1024 : 1024UL * 1024 * 1024;
			end -= suffixLength;
		}

		var size = ParseUInt64(value, start, end, 0, "size");
		if (size > ulong.MaxValue / multiplier)
			throw new ArgumentException("MMIO size overflows");
		return size * multiplier;
	}

	private static ulong ParseUInt64(string value, int start, int end, uint numberBase, string field)
	{
		if (start >= end)
			throw new ArgumentException("Missing MMIO " + field);
		var allowHexPrefix = numberBase == 0;
		if (allowHexPrefix)
			numberBase = 10;
		if (allowHexPrefix && end - start > 2 && value[start] == '0' && (value[start + 1] == 'x' || value[start + 1] == 'X'))
		{
			numberBase = 16;
			start += 2;
		}
		if (start >= end)
			throw new ArgumentException("Missing MMIO " + field);

		ulong result = 0;
		for (var index = start; index < end; index++)
		{
			var character = value[index];
			uint digit;
			if (character >= '0' && character <= '9')
				digit = (uint)(character - '0');
			else if (numberBase == 16 && character >= 'a' && character <= 'f')
				digit = (uint)(character - 'a' + 10);
			else if (numberBase == 16 && character >= 'A' && character <= 'F')
				digit = (uint)(character - 'A' + 10);
			else
				throw new ArgumentException("Invalid MMIO " + field);
			if (digit >= numberBase || result > (ulong.MaxValue - digit) / numberBase)
				throw new ArgumentException("MMIO " + field + " overflows");
			result = result * numberBase + digit;
		}

		return result;
	}

}
