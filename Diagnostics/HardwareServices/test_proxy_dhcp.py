# Copyright (c) MOSA Project. Licensed under the New BSD License.

import pathlib
import socket
import subprocess
import time
import unittest

DLL = pathlib.Path(__file__).resolve().parents[2] / "bin" / "Mosa.Tool.HardwareServices.dll"
MAC = bytes.fromhex("020000000001")


def option(code, value):
    return bytes((code, len(value))) + value


def request(mac=MAC, architecture=0, vendor=b"PXEClient:Arch:00000", message=1, pxe_options=None, extra=b""):
    header = bytearray(240)
    header[0:3] = bytes((1, 1, 6))
    header[4:8] = b"test"
    header[12:16] = socket.inet_aton("127.0.0.1")
    header[28:34] = mac
    header[236:240] = bytes((99, 130, 83, 99))
    options = option(53, bytes((message,))) + option(60, vendor)
    if architecture is not None:
        options += option(93, architecture.to_bytes(2, "big"))
    if pxe_options is not None:
        options += option(43, pxe_options)
    return bytes(header) + options + extra + b"\xff"


def options(packet):
    result = {}
    index = 0
    while index < len(packet):
        code = packet[index]
        index += 1
        if code == 255:
            break
        if code == 0:
            continue
        length = packet[index]
        index += 1
        result[code] = packet[index:index + length]
        index += length
    return result


class ProxyDhcpTests(unittest.TestCase):
    def setUp(self):
        self.client = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        self.client.bind(("127.0.0.1", 68))
        self.client.settimeout(0.25)
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as probe:
            probe.bind(("127.0.0.1", 0))
            self.port = probe.getsockname()[1]
        self.process = subprocess.Popen(["dotnet", str(DLL), "proxydhcp", "127.0.0.1", str(self.port),
                                         "127.0.0.1", "02:00:00:00:00:01", "bios.bin", "uefi.bin"],
                                        stdout=subprocess.DEVNULL, stderr=subprocess.PIPE)

    def tearDown(self):
        self.client.close()
        self.process.terminate()
        self.process.communicate(timeout=10)

    def exchange(self, packet):
        end = time.monotonic() + 8
        while time.monotonic() < end:
            if self.process.poll() is not None:
                self.fail(f"ProxyDHCP exited: {self.process.stderr.read().decode(errors='replace')}")
            self.client.sendto(packet, ("127.0.0.1", self.port))
            try:
                return self.client.recvfrom(1024)[0]
            except (socket.timeout, ConnectionResetError):
                pass
        self.fail("ProxyDHCP did not respond")

    def test_bios_and_uefi_responses_and_filters(self):
        for arch, filename in ((0, b"bios.bin"), (7, b"uefi.bin"), (9, b"uefi.bin")):
            response = self.exchange(request(architecture=arch))
            self.assertEqual(response[0:3], bytes((2, 1, 6)))
            self.assertEqual(response[4:8], b"test")
            self.assertEqual(response[16:20], b"\0" * 4)
            self.assertEqual(response[20:24], socket.inet_aton("127.0.0.1"))
            self.assertEqual(response[28:34], MAC)
            self.assertEqual(response[108:236].split(b"\0", 1)[0], filename)
        for packet in (request(mac=bytes.fromhex("020000000002")), request(vendor=b"Other"), request(architecture=11)):
            self.client.sendto(packet, ("127.0.0.1", self.port))
            with self.assertRaises(socket.timeout):
                self.client.recvfrom(1024)

    def test_vendor_architecture_when_option_93_absent(self):
        response = self.exchange(request(architecture=None, vendor=b"PXEClient:Arch:00009:UNDI:003016"))
        self.assertEqual(response[108:236].split(b"\0", 1)[0], b"uefi.bin")

    def test_default_does_not_change_ipxe_boot_file(self):
        response = self.exchange(request(extra=option(175, b"\x01")))
        self.assertEqual(response[108:236].split(b"\0", 1)[0], b"bios.bin")


class IpxeTests(ProxyDhcpTests):
    def setUp(self):
        self.client = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        self.client.bind(("127.0.0.1", 68))
        self.client.settimeout(0.25)
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as probe:
            probe.bind(("127.0.0.1", 0))
            self.port = probe.getsockname()[1]
        self.process = subprocess.Popen(["dotnet", str(DLL), "proxydhcp", "127.0.0.1", str(self.port),
                                         "127.0.0.1", "02:00:00:00:00:01", "bios.bin", "uefi.bin", "boot.ipxe"],
                                        stdout=subprocess.DEVNULL, stderr=subprocess.PIPE)

    def test_ipxe_gets_second_stage(self):
        for extra in (option(175, b"\x01"), option(77, b"iPXE"), option(77, b"\x04iPXE")):
            response = self.exchange(request(extra=extra))
            self.assertEqual(response[108:236].split(b"\0", 1)[0], b"boot.ipxe")
            self.assertEqual(options(response[240:])[67], b"boot.ipxe")

    def test_default_does_not_change_ipxe_boot_file(self):
        response = self.exchange(request())
        self.assertEqual(response[108:236].split(b"\0", 1)[0], b"bios.bin")


class StandardPortProxyTests(ProxyDhcpTests):
    def setUp(self):
        self.client = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        self.client.bind(("127.0.0.1", 68))
        self.client.settimeout(0.25)
        self.port = 67
        self.process = subprocess.Popen(["dotnet", str(DLL), "proxydhcp", "127.0.0.1", str(self.port),
                                         "127.0.0.1", "02:00:00:00:00:01", "bios.bin", "uefi.bin"],
                                        stdout=subprocess.DEVNULL, stderr=subprocess.PIPE)

    def test_pxe_boot_discovery_and_lease_request(self):
        item = option(71, b"\0\0\0\0") + b"\xff"
        response = self.exchange(request(message=3, pxe_options=item))
        self.assertEqual(options(response[240:])[53], b"\x05")
        self.assertEqual(options(options(response[240:])[43])[71], b"\0\0\0\0")
        self.client.sendto(request(message=3), ("127.0.0.1", self.port))
        with self.assertRaises(socket.timeout):
            self.client.recvfrom(1024)


class BinlTests(ProxyDhcpTests):
    def setUp(self):
        self.client = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        self.client.bind(("127.0.0.1", 68))
        self.client.settimeout(0.25)
        self.port = 4011
        self.process = subprocess.Popen(["dotnet", str(DLL), "proxydhcp", "127.0.0.1", str(self.port),
                                         "127.0.0.1", "02:00:00:00:00:01", "bios.bin", "uefi.bin"],
                                        stdout=subprocess.DEVNULL, stderr=subprocess.PIPE)

    def test_bios_and_uefi_responses_and_filters(self):
        item = option(71, b"\0\0\0\0") + b"\xff"
        for arch, filename in ((0, b"bios.bin"), (9, b"uefi.bin")):
            response = self.exchange(request(architecture=arch, message=3, pxe_options=item))
            self.assertEqual(response[4:8], b"test")
            self.assertEqual(response[16:20], b"\0" * 4)
            self.assertEqual(response[20:24], socket.inet_aton("127.0.0.1"))
            self.assertEqual(response[108:236].split(b"\0", 1)[0], filename)
            self.assertEqual(options(response[240:])[53], b"\x05")
            self.assertEqual(options(options(response[240:])[43])[71], b"\0\0\0\0")
        for packet in (request(), request(message=3, mac=bytes.fromhex("020000000002"), pxe_options=item),
                       request(message=3, pxe_options=option(71, b"\0\0\0\1") + b"\xff"),
                       request(message=3, pxe_options=b"\x47\x04\x00")):
            self.client.sendto(packet, ("127.0.0.1", self.port))
            with self.assertRaises(socket.timeout):
                self.client.recvfrom(1024)

    def test_vendor_architecture_when_option_93_absent(self):
        response = self.exchange(request(message=3, architecture=None, vendor=b"PXEClient:Arch:00009:UNDI:003016"))
        self.assertEqual(response[108:236].split(b"\0", 1)[0], b"uefi.bin")

    def test_default_does_not_change_ipxe_boot_file(self):
        response = self.exchange(request(message=3, extra=option(175, b"\x01")))
        self.assertEqual(response[108:236].split(b"\0", 1)[0], b"bios.bin")


if __name__ == "__main__":
    unittest.main()
