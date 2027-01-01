// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Utility.Lab.xUnit;

// Tests that start a real QEMU are skipped on machines without it.
internal static class QemuRequirement
{
	public static string SkipReason
		=> File.Exists(QemuDevice.FindExecutable(new DeviceConfig { Platform = "x64" })) ? null : "QEMU not found.";
}

internal sealed class QemuFactAttribute : FactAttribute
{
	public QemuFactAttribute() => Skip = QemuRequirement.SkipReason;
}

internal sealed class QemuTheoryAttribute : TheoryAttribute
{
	public QemuTheoryAttribute() => Skip = QemuRequirement.SkipReason;
}
