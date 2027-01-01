// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Diagnostics;
using Mosa.Runtime.RISCV64;
using Xunit;

namespace Mosa.Compiler.RISCV64.xUnit;

public sealed class DeviceTreeTests
{
	private readonly struct ArrayReader : IRISCV64DeviceTreeReader
	{
		private readonly byte[] bytes;

		public ArrayReader(byte[] bytes) => this.bytes = bytes;

		public byte Read8(uint offset) => bytes[offset];
	}

	private readonly struct StrictReader : IRISCV64DeviceTreeReader
	{
		private readonly byte[] bytes;

		public StrictReader(byte[] bytes) => this.bytes = bytes;

		public byte Read8(uint offset)
		{
			if (offset >= (uint)bytes.Length)
				throw new InvalidOperationException($"Out-of-range DTB read at 0x{offset:X}.");
			return bytes[offset];
		}
	}

	[Fact]
	public void QemuVirtDeviceTree_DiscoversBoundedSingleHartInventory()
	{
		var path = Environment.GetEnvironmentVariable("MOSA_RISCV64_DTB") ?? CreateQemuDeviceTree();
		var bytes = File.ReadAllBytes(path);
		var success = RISCV64DeviceTree.TryParse(new ArrayReader(bytes), (ulong)bytes.Length, out var inventory);
		Assert.True(success);
		Assert.Equal(0x80000000UL, inventory.RamAddress);
		Assert.Equal(0x08000000UL, inventory.RamSize);
		Assert.Equal(0x10000000UL, inventory.UartAddress);
		Assert.Equal(10u, inventory.UartInterrupt);
		Assert.Equal(0x0C000000UL, inventory.PlicAddress);
		Assert.Equal(0x00600000UL, inventory.PlicSize);
		Assert.Equal(95u, inventory.MaximumInterrupt);
		Assert.Equal(10000000UL, inventory.TimerFrequency);
		Assert.Equal(1u, inventory.ProcessorCount);
		Assert.Equal(1u, inventory.SupervisorContext);
		Assert.Equal(0x100000UL, inventory.PoweroffAddress);
		Assert.Equal(0u, inventory.PoweroffOffset);
		Assert.Equal(0x5555u, inventory.PoweroffValue);
		Assert.Equal(0x101000UL, inventory.RtcAddress);
		Assert.Equal(0x1000UL, inventory.RtcSize);
		Assert.Equal(8u, inventory.MmioDeviceCount);
		for (var index = 0; index < 8; index++)
		{
			var device = inventory.GetMmioDevice(index);
			Assert.Equal(0x10008000UL - (uint)index * 0x1000UL, device.Address);
			Assert.Equal(0x1000UL, device.Size);
			Assert.Equal(8u - (uint)index, device.Interrupt);
			Assert.NotEqual(0u, device.InterruptParent);
		}
	}

	[Fact]
	public void MalformedVirtioMmioRoutesAndRanges_AreRejected()
	{
		var path = Environment.GetEnvironmentVariable("MOSA_RISCV64_DTB") ?? CreateQemuDeviceTree();
		var original = File.ReadAllBytes(path);
		var structureOffset = Read32(original, 8);
		var structureEnd = structureOffset + Read32(original, 36);
		var stringsOffset = Read32(original, 12);
		var stringsEnd = stringsOffset + Read32(original, 32);
		var node = FindNode(original, structureOffset, structureEnd, FindString(structureOffset, structureEnd, original, "virtio_mmio@10008000"));
		var regName = FindString(stringsOffset, stringsEnd, original, "reg");
		var interruptsName = FindString(stringsOffset, stringsEnd, original, "interrupts");
		var parentName = FindString(stringsOffset, stringsEnd, original, "interrupt-parent");
		var reg = FindProperty(original, node, structureEnd, stringsOffset, regName);
		var interrupts = FindProperty(original, node, structureEnd, stringsOffset, interruptsName);
		var parent = FindProperty(original, node, structureEnd, stringsOffset, parentName);

		var overlap = (byte[])original.Clone();
		Write32(overlap, reg + 16, 0x10007000);
		AssertRejectedWithoutOutOfRangeReads(overlap, "overlapping VirtIO ranges");
		var small = (byte[])original.Clone();
		Write32(small, reg + 24, 0xFC);
		AssertRejectedWithoutOutOfRangeReads(small, "VirtIO range too small for configuration generation");
		var zeroIrq = (byte[])original.Clone();
		Write32(zeroIrq, interrupts + 12, 0);
		AssertRejectedWithoutOutOfRangeReads(zeroIrq, "zero VirtIO IRQ");
		var wrongParent = (byte[])original.Clone();
		Write32(wrongParent, parent + 12, Read32(original, (int)parent + 12) + 1);
		AssertRejectedWithoutOutOfRangeReads(wrongParent, "wrong VirtIO interrupt parent");
	}

	[Fact]
	public void QemuFirmwareConfiguration_IsOptionalAndRequiresCoherentDma()
	{
		var path = Environment.GetEnvironmentVariable("MOSA_RISCV64_DTB") ?? CreateQemuDeviceTree("-device ramfb");
		var bytes = File.ReadAllBytes(path);
		Assert.True(RISCV64DeviceTree.TryParse(new StrictReader(bytes), (ulong)bytes.Length, out var inventory));
		Assert.Equal(0x10100000UL, inventory.FirmwareConfigurationAddress);
		Assert.Equal(0x18UL, inventory.FirmwareConfigurationSize);
		Assert.True(inventory.FirmwareConfigurationDmaCoherent);

		var structureOffset = Read32(bytes, 8);
		var structureEnd = structureOffset + Read32(bytes, 36);
		var stringsOffset = Read32(bytes, 12);
		var stringsEnd = stringsOffset + Read32(bytes, 32);
		var node = FindNode(bytes, structureOffset, structureEnd, FindString(structureOffset, structureEnd, bytes, "fw-cfg@10100000"));
		var coherentName = FindString(stringsOffset, stringsEnd, bytes, "dma-coherent");
		var coherent = FindProperty(bytes, node, structureEnd, stringsOffset, coherentName);
		var incoherent = (byte[])bytes.Clone();
		Write32(incoherent, coherent - 12, 4); // Replace the zero-length property token with NOP.
		Write32(incoherent, coherent - 8, 0);
		Write32(incoherent, coherent - 4, 0);
		AssertRejectedWithoutOutOfRangeReads(incoherent, "incoherent fw_cfg");
	}

	[Fact]
	public void OpenSbiReservations_AreRetained()
	{
		var path = Environment.GetEnvironmentVariable("MOSA_RISCV64_DTB");
		var bytes = string.IsNullOrWhiteSpace(path) ? AddOpenSbiReservations(File.ReadAllBytes(CreateQemuDeviceTree())) : File.ReadAllBytes(path);
		Assert.True(RISCV64DeviceTree.TryParse(new StrictReader(bytes), (ulong)bytes.Length, out var inventory));
		Assert.Equal(2u, inventory.ReservationCount);
		Assert.Equal(0x80000000UL, inventory.GetReservation(0).Address);
		Assert.Equal(0x40000UL, inventory.GetReservation(0).Size);
		Assert.Equal(0x80040000UL, inventory.GetReservation(1).Address);
		Assert.Equal(0x20000UL, inventory.GetReservation(1).Size);
	}

	[Fact]
	public void OverlappingAndOverflowingRtcApertures_AreRejected()
	{
		var original = File.ReadAllBytes(CreateQemuDeviceTree());
		var structureOffset = Read32(original, 8);
		var structureEnd = structureOffset + Read32(original, 36);
		var stringsOffset = Read32(original, 12);
		var stringsEnd = stringsOffset + Read32(original, 32);
		var rtc = FindNode(original, structureOffset, structureEnd, FindString(structureOffset, structureEnd, original, "rtc@101000"));
		var regName = FindString(stringsOffset, stringsEnd, original, "reg");
		var reg = FindProperty(original, rtc, structureEnd, stringsOffset, regName);

		var overlap = (byte[])original.Clone();
		Write32(overlap, reg + 12, 0);
		Write32(overlap, reg + 16, 0x10000000);
		AssertRejectedWithoutOutOfRangeReads(overlap, "RTC overlaps UART");

		var overflow = (byte[])original.Clone();
		Write32(overflow, reg + 12, uint.MaxValue);
		Write32(overflow, reg + 16, uint.MaxValue);
		Write32(overflow, reg + 20, 0);
		Write32(overflow, reg + 24, 2);
		AssertRejectedWithoutOutOfRangeReads(overflow, "RTC aperture overflows the physical address space");
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void DisabledParentPreventsOkayDescendantsFromSatisfyingRequiredInventory(bool statusAfterChild)
	{
		var original = File.ReadAllBytes(CreateQemuDeviceTree());
		var modified = AddDisabledSocStatus(original, statusAfterChild);

		Assert.True(RISCV64DeviceTree.TryParse(new StrictReader(original), (ulong)original.Length, out var baseline));
		Assert.NotEqual(0ul, baseline.RtcAddress);
		AssertRejectedWithoutOutOfRangeReads(modified, "okay descendants of a disabled parent must not register required devices");
	}

	[Fact]
	public void InvalidHeader_IsRejected()
	{
		Assert.False(RISCV64DeviceTree.TryParse(new ArrayReader(new byte[64]), 64, out _));
		var highBitBytes = new byte[40];
		highBitBytes[0] = 0xD0;
		highBitBytes[1] = 0x0D;
		highBitBytes[2] = 0xFE;
		highBitBytes[3] = 0xED;
		Assert.Equal(0xD00DFEEDu, RISCV64DeviceTree.Read32(new StrictReader(highBitBytes), 0));
		Assert.False(RISCV64DeviceTree.TryParse(new StrictReader(highBitBytes), 40, out _));
	}

	[Fact]
	public void SizeLimitAndWrongBootHart_AreRejected()
	{
		var path = Environment.GetEnvironmentVariable("MOSA_RISCV64_DTB") ?? CreateQemuDeviceTree();
		var bytes = File.ReadAllBytes(path);
		Assert.False(RISCV64DeviceTree.TryParse(new ArrayReader(bytes), 40, out _));
		Assert.False(RISCV64DeviceTree.TryParse(new ArrayReader(bytes), (ulong)bytes.Length, 1, out _));
		var declaredSize = (int)Read32(bytes, 4);
		Assert.True(declaredSize <= bytes.Length);
		var truncated = bytes[..(declaredSize - 1)];
		AssertRejectedWithoutOutOfRangeReads(truncated);
	}

	[Fact]
	public void MalformedStructures_AreRejectedWithoutOutOfRangeReads()
	{
		var path = Environment.GetEnvironmentVariable("MOSA_RISCV64_DTB") ?? CreateQemuDeviceTree();
		var original = File.ReadAllBytes(path);
		var structureOffset = Read32(original, 8);
		var structureSize = Read32(original, 36);
		var stringsOffset = Read32(original, 12);
		var stringsSize = Read32(original, 32);

		var truncatedEnd = (byte[])original.Clone();
		Write32(truncatedEnd, 36u, structureSize - 4);
		AssertRejectedWithoutOutOfRangeReads(truncatedEnd);

		var unterminatedNode = (byte[])original.Clone();
		unterminatedNode[structureOffset + 4] = 1;
		for (var offset = structureOffset + 5; offset < structureOffset + structureSize; offset++)
			unterminatedNode[offset] = 1;
		AssertRejectedWithoutOutOfRangeReads(unterminatedNode);

		var unterminatedPropertyName = (byte[])original.Clone();
		for (var offset = stringsOffset; offset < stringsOffset + stringsSize; offset++)
			unterminatedPropertyName[offset] = 1;
		AssertRejectedWithoutOutOfRangeReads(unterminatedPropertyName);

		var excessiveInterruptCount = (byte[])original.Clone();
		var ndevNameOffset = FindString(stringsOffset, stringsOffset + stringsSize, original, "riscv,ndev");
		var propertyOffset = FindProperty(original, structureOffset, structureOffset + structureSize, stringsOffset, ndevNameOffset);
		Write32(excessiveInterruptCount, propertyOffset + 12, 256);
		AssertRejectedWithoutOutOfRangeReads(excessiveInterruptCount);
	}

	[Fact]
	public void InvalidRoutesAndPoweroffAddresses_AreRejected()
	{
		var path = Environment.GetEnvironmentVariable("MOSA_RISCV64_DTB") ?? CreateQemuDeviceTree();
		var original = File.ReadAllBytes(path);
		var structureOffset = Read32(original, 8);
		var structureEnd = structureOffset + Read32(original, 36);
		var stringsOffset = Read32(original, 12);
		var stringsEnd = stringsOffset + Read32(original, 32);

		var routesName = FindString(stringsOffset, stringsEnd, original, "interrupts-extended");
		var plicNode = FindNode(original, structureOffset, structureEnd, FindString(structureOffset, structureEnd, original, "plic@c000000"));
		var routesProperty = FindProperty(original, plicNode, structureEnd, stringsOffset, routesName);
		var wrongFirstRoute = (byte[])original.Clone();
		Write32(wrongFirstRoute, routesProperty + 12, 9);
		AssertRejectedWithoutOutOfRangeReads(wrongFirstRoute, "wrong first PLIC route");
		var wrongSecondRoute = (byte[])original.Clone();
		Write32(wrongSecondRoute, routesProperty + 24, 11);
		AssertRejectedWithoutOutOfRangeReads(wrongSecondRoute, "wrong second PLIC route");

		// OpenSBI hides the M-mode external route from S-mode by replacing IRQ 11
		// with UInt32.MaxValue. The supervisor external route must remain IRQ 9.
		var openSbiFixedRoutes = (byte[])original.Clone();
		Write32(openSbiFixedRoutes, routesProperty + 16, uint.MaxValue);
		Assert.True(RISCV64DeviceTree.TryParse(new StrictReader(openSbiFixedRoutes), (ulong)openSbiFixedRoutes.Length, out _));
		var invalidHiddenRoute = (byte[])original.Clone();
		Write32(invalidHiddenRoute, routesProperty + 16, uint.MaxValue - 1);
		AssertRejectedWithoutOutOfRangeReads(invalidHiddenRoute, "invalid hidden PLIC route");

		var regName = FindString(stringsOffset, stringsEnd, original, "reg");
		var testNode = FindNode(original, structureOffset, structureEnd, FindString(structureOffset, structureEnd, original, "test@100000"));
		var testReg = FindProperty(original, testNode, structureEnd, stringsOffset, regName);
		var offsetName = FindString(stringsOffset, stringsEnd, original, "offset");
		var poweroffNode = FindNode(original, structureOffset, structureEnd, FindString(structureOffset, structureEnd, original, "poweroff"));
		var poweroffOffset = FindProperty(original, poweroffNode, structureEnd, stringsOffset, offsetName);

		var zeroBase = (byte[])original.Clone();
		Write32(zeroBase, testReg + 12, 0);
		Write32(zeroBase, testReg + 16, 0);
		AssertRejectedWithoutOutOfRangeReads(zeroBase, "zero syscon base");

		var excessiveOffset = (byte[])original.Clone();
		Write32(excessiveOffset, testReg + 20, 0);
		Write32(excessiveOffset, testReg + 24, 4);
		Write32(excessiveOffset, poweroffOffset + 12, 4);
		AssertRejectedWithoutOutOfRangeReads(excessiveOffset, "poweroff offset beyond syscon");

		var unalignedOffset = (byte[])original.Clone();
		Write32(unalignedOffset, poweroffOffset + 12, 1);
		AssertRejectedWithoutOutOfRangeReads(unalignedOffset, "unaligned poweroff offset");

		var unsupportedBoundary = (byte[])original.Clone();
		Write32(unsupportedBoundary, testReg + 20, 0);
		Write32(unsupportedBoundary, testReg + 24, 8);
		Write32(unsupportedBoundary, poweroffOffset + 12, 4);
		AssertRejectedWithoutOutOfRangeReads(unsupportedBoundary, "unsupported poweroff offset");

		var wrongValue = (byte[])original.Clone();
		var valueName = FindString(stringsOffset, stringsEnd, original, "value");
		var poweroffValue = FindProperty(original, poweroffNode, structureEnd, stringsOffset, valueName);
		Write32(wrongValue, poweroffValue + 12, 0x7777);
		AssertRejectedWithoutOutOfRangeReads(wrongValue, "unsupported poweroff value");
	}

	private static byte[] AddOpenSbiReservations(byte[] original)
	{
		original = AppendString(original, "no-map");
		var structureOffset = Read32(original, 8);
		var structureEnd = structureOffset + Read32(original, 36);
		var stringsOffset = Read32(original, 12);
		var stringsEnd = stringsOffset + Read32(original, 32);
		var insertion = FindNode(original, structureOffset, structureEnd, FindString(structureOffset, structureEnd, original, "poweroff"));
		var bytes = new List<byte>();
		void Token(uint value) { var token = new byte[4]; Write32(token, 0, value); bytes.AddRange(token); }
		void Name(string value) { bytes.AddRange(System.Text.Encoding.ASCII.GetBytes(value + "\0")); while (bytes.Count % 4 != 0) bytes.Add(0); }
		void Property(string name, byte[] payload)
		{
			var nameOffset = FindString(stringsOffset, stringsEnd, original, name);
			if (nameOffset == 0)
				throw new InvalidOperationException("DTB property name was not found: " + name);
			Token(3); Token((uint)payload.Length); Token(nameOffset - stringsOffset); bytes.AddRange(payload); while (bytes.Count % 4 != 0) bytes.Add(0);
		}
		Token(1); Name("reserved-memory");
		Property("#address-cells", new byte[] { 0, 0, 0, 2 });
		Property("#size-cells", new byte[] { 0, 0, 0, 2 });
		Property("ranges", Array.Empty<byte>());
		foreach (var reservation in new[] { (Name: "mmode_resv1@80000000", Address: 0x80000000u, Size: 0x40000u), (Name: "mmode_resv0@80040000", Address: 0x80040000u, Size: 0x20000u) })
		{
			Token(1); Name(reservation.Name);
			var reg = new byte[16];
			Write32(reg, 4, reservation.Address); Write32(reg, 12, reservation.Size);
			Property("reg", reg);
			Property("no-map", Array.Empty<byte>());
			Token(2);
		}
		Token(2);
		return InsertStructureBytes(original, insertion, bytes.ToArray());
	}

	private static byte[] AppendString(byte[] original, string value)
	{
		var stringsOffset = Read32(original, 12);
		var stringsSize = Read32(original, 32);
		var payload = System.Text.Encoding.ASCII.GetBytes(value + "\0");
		var result = new byte[original.Length + payload.Length];
		Array.Copy(original, result, original.Length);
		Array.Copy(payload, 0, result, original.Length, payload.Length);
		Write32(result, 4, (uint)result.Length);
		Write32(result, 32, stringsSize + (uint)payload.Length);
		return result;
	}

	private static byte[] InsertStructureBytes(byte[] original, uint insertion, byte[] addedBytes)
	{
		var result = new byte[original.Length + addedBytes.Length];
		Array.Copy(original, 0, result, 0, (int)insertion);
		Array.Copy(addedBytes, 0, result, (int)insertion, addedBytes.Length);
		Array.Copy(original, (int)insertion, result, (int)insertion + addedBytes.Length, original.Length - (int)insertion);
		Write32(result, 4, (uint)result.Length);
		Write32(result, 36, Read32(original, 36) + (uint)addedBytes.Length);
		Write32(result, 12, Read32(original, 12) + (uint)addedBytes.Length);
		return result;
	}

	private static byte[] AddDisabledSocStatus(byte[] original, bool afterChild)
	{
		var structureOffset = Read32(original, 8);
		var structureSize = Read32(original, 36);
		var structureEnd = structureOffset + structureSize;
		var stringsOffset = Read32(original, 12);
		var stringsSize = Read32(original, 32);
		var stringsEnd = stringsOffset + stringsSize;
		var soc = FindNode(original, structureOffset, structureEnd, FindString(structureOffset, structureEnd, original, "soc"));
		var rtc = FindNode(original, structureOffset, structureEnd, FindString(structureOffset, structureEnd, original, "rtc@101000"));
		var insertion = afterChild ? FindChildEnd(original, rtc, structureEnd) : soc + 4 + 4; // BeginNode token and aligned "soc\\0" name.
		var statusName = FindString(stringsOffset, stringsEnd, original, "status");
		var property = CreateStatusProperty(statusName - stringsOffset, "disabled");
		var childStatus = CreateStatusProperty(statusName - stringsOffset, "okay");
		var rtcNameEnd = rtc + 4;
		while (original[rtcNameEnd++] != 0) { }
		rtcNameEnd = (rtcNameEnd + 3) & ~3u;
		var childInsertion = rtcNameEnd;
		var insertions = new[] { (Offset: insertion, Bytes: property), (Offset: childInsertion, Bytes: childStatus) }
			.OrderBy(item => item.Offset).ToArray();
		var added = insertions.Sum(item => item.Bytes.Length);
		var result = new byte[original.Length + added];
		var source = 0;
		var destination = 0;
		foreach (var item in insertions)
		{
			var count = (int)item.Offset - source;
			Array.Copy(original, source, result, destination, count);
			source += count;
			destination += count;
			Array.Copy(item.Bytes, 0, result, destination, item.Bytes.Length);
			destination += item.Bytes.Length;
		}
		Array.Copy(original, source, result, destination, original.Length - source);
		Write32(result, 4, (uint)result.Length);
		Write32(result, 36, structureSize + (uint)added);
		Write32(result, 12, stringsOffset + (uint)added);
		return result;
	}

	private static byte[] CreateStatusProperty(uint nameOffset, string value)
	{
		var payload = System.Text.Encoding.ASCII.GetBytes(value + "\0");
		var property = new byte[12 + ((payload.Length + 3) & ~3)];
		Write32(property, 0, 3);
		Write32(property, 4, (uint)payload.Length);
		Write32(property, 8, nameOffset);
		Array.Copy(payload, 0, property, 12, payload.Length);
		return property;
	}

	private static uint FindChildEnd(byte[] bytes, uint node, uint end)
	{
		var position = node + 4;
		while (bytes[position++] != 0) { }
		position = (position + 3) & ~3u;
		var depth = 0;
		while (position < end)
		{
			var token = Read32(bytes, (int)position);
			position += 4;
			if (token == 1)
			{
				depth++;
				while (bytes[position++] != 0) { }
				position = (position + 3) & ~3u;
			}
			else if (token == 2)
			{
				if (depth == 0)
					return position;
				depth--;
			}
			else if (token == 3)
			{
				var length = Read32(bytes, (int)position);
				position += 8;
				position = (position + length + 3) & ~3u;
			}
			else if (token != 4)
				throw new InvalidOperationException("Unexpected DTB test token.");
		}
		throw new InvalidOperationException("DTB child end was not found.");
	}

	private static uint FindNode(byte[] bytes, uint start, uint end, uint nameOffset)
	{
		var position = start;
		while (position < end)
		{
			var token = Read32(bytes, (int)position);
			position += 4;
			if (token == 1)
			{
				if (position == nameOffset)
					return position - 4;
				while (bytes[position++] != 0) { }
				position = (position + 3) & ~3u;
			}
			else if (token == 3)
			{
				var length = Read32(bytes, (int)position);
				position += 8;
				position = (position + length + 3) & ~3u;
			}
			else if (token == 9)
			{
				break;
			}
			else if (token != 2 && token != 4)
			{
				throw new InvalidOperationException("Unexpected DTB test token.");
			}
		}
		throw new InvalidOperationException("DTB test node was not found.");
	}

	private static void AssertRejectedWithoutOutOfRangeReads(byte[] bytes, string reason = null) =>
		Assert.False(RISCV64DeviceTree.TryParse(new StrictReader(bytes), (ulong)bytes.Length, out _), reason);

	private static uint Read32(byte[] bytes, int offset) =>
		(uint)(bytes[offset] << 24 | bytes[offset + 1] << 16 | bytes[offset + 2] << 8 | bytes[offset + 3]);

	private static void Write32(byte[] bytes, uint offset, uint value)
	{
		bytes[offset] = (byte)(value >> 24);
		bytes[offset + 1] = (byte)(value >> 16);
		bytes[offset + 2] = (byte)(value >> 8);
		bytes[offset + 3] = (byte)value;
	}

	private static uint FindString(uint start, uint end, byte[] bytes, string value)
	{
		for (var offset = start; offset + (uint)value.Length < end; offset++)
		{
			var matches = true;
			for (var index = 0; index < value.Length; index++)
				matches &= bytes[offset + (uint)index] == (byte)value[index];
			if (matches && bytes[offset + (uint)value.Length] == 0)
				return offset;
		}
		throw new InvalidOperationException("DTB test string was not found.");
	}

	private static uint FindProperty(byte[] bytes, uint start, uint end, uint stringsOffset, uint nameOffset)
	{
		var position = start;
		while (position < end)
		{
			var token = Read32(bytes, (int)position);
			position += 4;
			if (token == 1)
			{
				while (bytes[position++] != 0) { }
				position = (position + 3) & ~3u;
			}
			else if (token == 2 || token == 4)
			{
			}
			else if (token == 3)
			{
				var length = Read32(bytes, (int)position);
				var propertyName = Read32(bytes, (int)position + 4);
				position += 8;
				if (propertyName == nameOffset - stringsOffset)
					return position - 12;
				position = (position + length + 3) & ~3u;
			}
			else if (token == 9)
			{
				break;
			}
			else
			{
				throw new InvalidOperationException("Unexpected DTB test token.");
			}
		}
		throw new InvalidOperationException("DTB test property was not found.");
	}

	private static string CreateQemuDeviceTree(string additionalArguments = null)
	{
		var path = Path.Combine(Path.GetTempPath(), $"mosa-riscv64-{Guid.NewGuid():N}.dtb");
		var start = new ProcessStartInfo("qemu-system-riscv64", $"-machine virt,dumpdtb={path} -m 128M -smp 1 -display none -S {additionalArguments}")
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};
		using var process = Process.Start(start);
		try
		{
			var deadline = DateTime.UtcNow.AddSeconds(5);
			while (!File.Exists(path) && DateTime.UtcNow < deadline)
			{
				if (process.HasExited)
					break;
				Thread.Sleep(25);
			}
			if (!File.Exists(path))
				throw new InvalidOperationException("QEMU did not emit a RISC-V device tree.");
			return path;
		}
		finally
		{
			if (!process.HasExited)
				process.Kill(entireProcessTree: true);
			process.WaitForExit();
		}
	}
}
