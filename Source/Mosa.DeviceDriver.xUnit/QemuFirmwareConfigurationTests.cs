// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System;
using System.Collections.Generic;
using Mosa.Kernel.BareMetal;
using Xunit;

namespace Mosa.Kernel.BareMetal
{
	public static class Platform
	{
		public static class IO
		{
			internal static readonly Dictionary<ushort, Queue<byte>> Selectors = new Dictionary<ushort, Queue<byte>>();
			internal static ushort Selected;

			public static byte In8(ushort address)
			{
				Assert.Equal(0x511, address);
				return Selectors.TryGetValue(Selected, out var values) && values.Count != 0 ? values.Dequeue() : (byte)0;
			}

			public static void Out16(ushort address, ushort value)
			{
				Assert.Equal(0x510, address);
				Selected = value;
			}
		}
	}
}

namespace Mosa.DeviceDriver.xUnit
{
	public sealed class QemuFirmwareConfigurationTests
	{
		[Fact]
		public void ReadsBoundedNullTerminatedCommandLine()
		{
			Reset();
			SetBytes(0, new byte[] { (byte)'Q', (byte)'E', (byte)'M', (byte)'U' });
			SetUInt32(0x14, 6);
			SetBytes(0x15, new byte[] { (byte)'a', (byte)'=', (byte)'1', (byte)',', (byte)'b', 0, (byte)'x' });

			Assert.Equal("a=1,b", QemuFirmwareConfiguration.ReadKernelCommandLine());
		}

		[Fact]
		public void MissingSignatureOrZeroSizeMeansEntryAbsent()
		{
			Reset();
			Assert.Null(QemuFirmwareConfiguration.ReadKernelCommandLine());

			SetBytes(0, new byte[] { (byte)'Q', (byte)'E', (byte)'M', (byte)'U' });
			SetUInt32(0x14, 0);
			Assert.Null(QemuFirmwareConfiguration.ReadKernelCommandLine());
		}

		[Theory]
		[InlineData(65537u)]
		[InlineData(2u)]
		public void RejectsOversizeOrUnterminatedCommandLine(uint size)
		{
			Reset();
			SetBytes(0, new byte[] { (byte)'Q', (byte)'E', (byte)'M', (byte)'U' });
			SetUInt32(0x14, size);
			SetBytes(0x15, new byte[] { (byte)'x', (byte)'y' });

			Assert.Throws<InvalidOperationException>(() => QemuFirmwareConfiguration.ReadKernelCommandLine());
		}

		[Fact]
		public void AcceptsOnlySingleProcessorIrq0OverrideProfile()
		{
			Reset();
			SetBytes(0, new byte[] { (byte)'Q', (byte)'E', (byte)'M', (byte)'U' });
			SetUInt16(0x05, 1);
			SetUInt16(0x0F, 1);
			SetUInt32(0x8002, 1);

			Assert.True(QemuFirmwareConfiguration.TryGetMicrovmLegacyTimerProfile(out var supported));
			Assert.True(supported);
		}

		[Theory]
		[InlineData(2u, 1u, 1u)]
		[InlineData(1u, 2u, 1u)]
		[InlineData(1u, 1u, 0u)]
		public void RejectsOtherProcessorOrIrq0Profiles(uint processors, uint maximumProcessors, uint irq0Override)
		{
			Reset();
			SetBytes(0, new byte[] { (byte)'Q', (byte)'E', (byte)'M', (byte)'U' });
			SetUInt16(0x05, (ushort)processors);
			SetUInt16(0x0F, (ushort)maximumProcessors);
			SetUInt32(0x8002, irq0Override);

			Assert.True(QemuFirmwareConfiguration.TryGetMicrovmLegacyTimerProfile(out var supported));
			Assert.False(supported);
		}

		[Fact]
		public void MissingQemuSignatureDoesNotClaimMicrovmProfile()
		{
			Reset();
			Assert.False(QemuFirmwareConfiguration.TryGetMicrovmLegacyTimerProfile(out var supported));
			Assert.False(supported);
		}

		private static void Reset()
		{
			Platform.IO.Selectors.Clear();
			Platform.IO.Selected = 0;
		}

		private static void SetUInt16(ushort selector, ushort value)
			=> SetBytes(selector, new byte[] { (byte)value, (byte)(value >> 8) });

		private static void SetUInt32(ushort selector, uint value)
			=> SetBytes(selector, new byte[] { (byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24) });

		private static void SetBytes(ushort selector, byte[] bytes)
			=> Platform.IO.Selectors[selector] = new Queue<byte>(bytes);
	}
}
