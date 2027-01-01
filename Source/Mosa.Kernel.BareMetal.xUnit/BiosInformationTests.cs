// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Buffers.Binary;
using System.Text;
using Mosa.Kernel.BareMetal.MultibootSpecification;
using Mosa.Kernel.BareMetal.x86;
using Mosa.Runtime;
using Xunit;

namespace Mosa.Kernel.BareMetal
{
	internal static class Multiboot
	{
		[ThreadStatic]
		internal static BootProtocol Protocol;
		[ThreadStatic]
		internal static MultibootV2 V2;
	}

	internal static class BootOptions
	{
		internal static bool IsValue(string key, string value) => false;
	}
}

namespace Mosa.Kernel.BareMetal.xUnit
{
	public sealed class BiosInformationTests
	{
		[Fact]
		public void ReportsSmbiosTableFromType13TagInsteadOfAcpiTag()
		{
			var table = new List<byte> { 0, 9, 0, 0, 1, 2, 0, 0, 3 };
			table.AddRange(Encoding.ASCII.GetBytes("Vendor\0Version\001/02/2026\0\0"));
			table.AddRange(new byte[] { 127, 4, 0, 0, 0, 0 });
			var data = new byte[8 + table.Count];
			data[0] = 3;
			data[1] = 2;
			table.CopyTo(data, 8);
			SetUp((15u, new byte[36]), (13u, data));
			var events = new Dictionary<string, string>();
			Debug.ObserveFirmwareReport = (name, value) => events[name] = value;
			try
			{
				BiosInformation.Report();
				Assert.Equal("Vendor", events["bios.vendor"]);
				Assert.Equal("Version", events["bios.version"]);
				Assert.False(events.ContainsKey("bios.table_unavailable"));
			}
			finally
			{
				Reset();
			}
		}

		[Fact]
		public void AcpiTagAloneDoesNotSupplySmbios()
		{
			SetUp((15u, new byte[36]));
			var events = new List<string>();
			Debug.ObserveFirmwareReport = (name, value) => events.Add(name);
			try
			{
				BiosInformation.Report();
				Assert.Contains("bios.entry_unavailable", events);
				Assert.DoesNotContain("bios.vendor", events);
			}
			finally
			{
				Reset();
			}
		}

		[Theory]
		[InlineData(0)]
		[InlineData(7)]
		[InlineData(8)]
		public void RejectsShortOrEmptySmbiosTag(int size)
		{
			SetUp((13u, new byte[size]));
			var events = new List<string>();
			Debug.ObserveFirmwareReport = (name, value) => events.Add(name);
			try
			{
				BiosInformation.Report();
				Assert.Contains(size < 8 ? "bios.entry_unavailable" : "bios.table_unavailable", events);
				Assert.DoesNotContain("bios.vendor", events);
			}
			finally
			{
				Reset();
			}
		}

		private static void SetUp(params (uint Type, byte[] Data)[] tags)
		{
			const int info = 0x100;
			Pointer.Memory = new byte[0x1000];
			var offset = info + 8;
			foreach (var tag in tags)
			{
				Write32(offset, tag.Type);
				Write32(offset + 4, (uint)(8 + tag.Data.Length));
				tag.Data.CopyTo(Pointer.Memory, offset + 8);
				offset += (8 + tag.Data.Length + 7) & ~7;
			}

			Write32(offset + 4, 8);
			Write32(info, (uint)(offset + 8 - info));
			Multiboot.V2 = new MultibootV2(new Pointer(info));
			Multiboot.Protocol = BootProtocol.MultibootV2;
			Debug.IsEnabled = true;
		}

		private static void Write32(int address, uint value)
			=> BinaryPrimitives.WriteUInt32LittleEndian(Pointer.Memory.AsSpan(address), value);

		private static void Reset()
		{
			Debug.ObserveFirmwareReport = null;
			Debug.IsEnabled = false;
			Multiboot.Protocol = BootProtocol.None;
			Multiboot.V2 = default;
			Pointer.Memory = null;
		}
	}
}
