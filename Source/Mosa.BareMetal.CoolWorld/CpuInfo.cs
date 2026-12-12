// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Kernel.BareMetal;

namespace Mosa.BareMetal.CoolWorld;

public static class CpuInfo
{
	public static string FirmwareSummary => ProcessorInformation.IsAvailable
		? "Firmware CPUs: " + ProcessorInformation.FirmwareEnabled + " enabled / " + ProcessorInformation.FirmwareEntries + " entries"
		: "Firmware CPUs: unavailable";

	public static string OperatingSystemSummary => "OS CPUs: " + System.Environment.ProcessorCount + " online";
}
