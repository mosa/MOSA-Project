// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Collections.Generic;
using Mosa.DeviceDriver.ISA;
using Mosa.DeviceDriver.PCI.VirtIO.Devices;
using Mosa.DeviceSystem.Disks;
using Mosa.DeviceSystem.Framework;
using Mosa.DeviceSystem.HardwareAbstraction;
using Mosa.DeviceSystem.Services;
using Mosa.Kernel.BareMetal;
using Mosa.Runtime.x86;

namespace Mosa.Tests.IDEProbe;

public static class Program
{
    private const ulong Sectors = 8192;
    private const ulong LargeSectors = (1UL << 32) + Sectors;

    public static void Main()
    {
        HAL.Set(new HardwareAbstractionLayer());
        var primary = Create(0x1F0, 0x3F6);
        var secondary = Create(0x170, 0x376);
        Check(primary, 0, 0);
        Check(primary, 1, 1);
        Check(secondary, 0, 2);
        Check(secondary, 1, 3);
        var devices = Mosa.Kernel.BareMetal.Kernel.ServiceManager.GetFirstService<DeviceService>().GetDevices<VirtIOBlock>();
        if (devices.Count != 2)
            Fail("VirtIO block discovery");
        var writable = 0;
        var readOnly = 0;
        foreach (var device in devices)
        {
            if (device.Status != DeviceStatus.Online)
                Fail("VirtIO block offline");
            var disk = (VirtIOBlock)device.DeviceDriver;
            if (disk.CanWrite(0))
            {
                writable++;
                Check(disk, 0, 4);
            }
            else
            {
                readOnly++;
                var buffer = new byte[512];
                if (!disk.Open(0) || disk.GetTotalSectors(0) != Sectors || !disk.ReadBlock(0, 0, 1, buffer) || buffer[0] != 0x4D || buffer[1] != 0x49 || buffer[2] != 0x44 || buffer[3] != 5 || disk.WriteBlock(0, 0, 1, buffer))
                    Fail("VirtIO read-only disk");
                Log("read-only verified");
            }
        }
        if (writable != 1 || readOnly != 1)
            Fail("VirtIO read-only feature");
        Log("IDE probe: checks passed");
        Native.Out8(0xF4, 0x10);
        while (true) { }
    }

    private static IDEController Create(ushort command, ushort control)
    {
        var resources = new HardwareResources(new List<IOPortRegion> { new(command, 8), new(control, 1) }, new List<AddressRegion>());
        var controller = new IDEController();
        controller.Setup(new Device { Resources = resources });
        controller.Initialize();
        controller.Probe();
        if (controller.Device.Status != DeviceStatus.Available)
            Fail("controller probe");
        controller.Start();
        return controller;
    }

    private static void Check(IDiskControllerDevice controller, uint drive, byte id)
    {
        Native.Out8(0xE9, (byte)('0' + id));
        Native.Out8(0xE9, (byte)'\n');
        var sectors = id == 0 ? LargeSectors : Sectors;
        if (!controller.Open(drive) || controller.GetSectorSize(drive) != 512 || controller.GetTotalSectors(drive) != sectors || !controller.CanWrite(drive))
            Fail("discovery or geometry");
        var data = new byte[1024];
        if (!controller.ReadBlock(drive, 0, 1, data) || data[0] != 0x4D || data[1] != 0x49 || data[2] != 0x44 || data[3] != id)
            Fail("disposable disk identity");
        if (controller.ReadBlock(2, 0, 1, data) || controller.ReadBlock(drive, sectors, 1, data) || controller.ReadBlock(drive, sectors - 1, 2, data) || controller.WriteBlock(drive, sectors, 1, data) || controller.ReadBlock(drive, 0, 2, new byte[512]) || controller.ReadBlock(drive, 0, 1, null))
            Fail("invalid request accepted");
        if (!controller.ReadBlock(drive, 1, 1, data))
            Fail("read phase marker");
        var persisted = data[0] == 0xA5;
        if (!persisted)
        {
            if (data[0] != 0)
                Fail("unexpected phase marker");
            Write(controller, drive, id, 1, 2);
            Write(controller, drive, id, sectors - 1, 1);
            if (id == 4)
                Write(controller, drive, id, 100, 130);
            if (id == 0)
            {
                Write(controller, drive, id, (1UL << 28) - 1, 2);
                Write(controller, drive, id, (1UL << 32) - 1, 2);
            }
        }
        Verify(controller, drive, id, 1, 2);
        Verify(controller, drive, id, sectors - 1, 1);
        if (id == 4)
            Verify(controller, drive, id, 100, 130);
        if (id == 0)
        {
            Verify(controller, drive, id, (1UL << 28) - 1, 2);
            Verify(controller, drive, id, (1UL << 32) - 1, 2);
        }
        Log(persisted ? "persistence verified" : "write and read verified");
    }

    private static byte Pattern(byte id, uint index) => index == 0 ? (byte)0xA5 : (byte)(id * 37 + index * 13 + 19);

    private static void Write(IDiskControllerDevice controller, uint drive, byte id, ulong block, uint count)
    {
        var data = new byte[count * 512];
        for (var index = 0U; index < data.Length; index++)
            data[index] = Pattern(id, index);
        if (!controller.WriteBlock(drive, block, count, data))
            Fail("write or cache flush");
    }

    private static void Verify(IDiskControllerDevice controller, uint drive, byte id, ulong block, uint count)
    {
        var data = new byte[count * 512];
        if (!controller.ReadBlock(drive, block, count, data))
            Fail("read");
        for (var index = 0U; index < data.Length; index++)
            if (data[index] != Pattern(id, index))
                Fail("data mismatch");
    }

    private static void Log(string message)
    {
        for (var index = 0; index < message.Length; index++)
            Native.Out8(0xE9, (byte)message[index]);
        Native.Out8(0xE9, (byte)'\n');
    }

    private static void Fail(string message)
    {
        Log(message);
        Native.Out8(0xF4, 0x11);
        while (true) { }
    }
}
