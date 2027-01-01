# Copyright (c) MOSA Project. Licensed under the New BSD License.

import pathlib
import socket
import subprocess
import sys
import unittest

DLL = pathlib.Path(__file__).resolve().parents[2] / "bin" / "Mosa.Tool.HardwareDebugger.dll"


class WakeOnLanTests(unittest.TestCase):
    def setUp(self):
        self.receiver = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        self.receiver.bind(("127.0.0.1", 0))
        self.receiver.settimeout(0.3)
        self.addCleanup(self.receiver.close)
        self.port = str(self.receiver.getsockname()[1])

    def run_tool(self, *args):
        return subprocess.run(["dotnet", str(DLL), "wake", *args], capture_output=True, text=True, timeout=15)

    def test_magic_packet_and_source(self):
        mac = bytes.fromhex("020102030405")
        result = self.run_tool("02:01:02:03:04:05", "127.0.0.1", self.port, "127.0.0.1")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("not confirmed", result.stdout)
        self.assertIn("Wake-on-LAN packet sent to 020102030405", result.stdout)
        packet, sender = self.receiver.recvfrom(1024)
        self.assertEqual(packet, b"\xff" * 6 + mac * 16)
        self.assertEqual(sender[0], "127.0.0.1")
        with self.assertRaises(socket.timeout):
            self.receiver.recvfrom(1024)

    def test_hyphenated_address(self):
        result = self.run_tool("02-01-02-03-04-05", "127.0.0.1", self.port)
        self.assertEqual(result.returncode, 0, result.stderr)
        packet, _ = self.receiver.recvfrom(1024)
        self.assertEqual(packet, b"\xff" * 6 + bytes.fromhex("020102030405") * 16)

    def test_multiple_targets_are_sent_once_each(self):
        result = self.run_tool("02:01:02:03:04:05,02-01-02-03-04-06,020102030405", "127.0.0.1", self.port)
        self.assertEqual(result.returncode, 0, result.stderr)
        for mac in (bytes.fromhex("020102030405"), bytes.fromhex("020102030406")):
            packet, _ = self.receiver.recvfrom(1024)
            self.assertEqual(packet, b"\xff" * 6 + mac * 16)
        with self.assertRaises(socket.timeout):
            self.receiver.recvfrom(1024)

    @unittest.skipUnless(sys.platform == "win32", "uses the Windows MOSA registry setting")
    def test_registry_mac_fallback(self):
        import winreg

        try:
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Software\Mosa") as key:
                mac_text, _ = winreg.QueryValueEx(key, "DebugDeviceMAC")
        except FileNotFoundError:
            self.skipTest("DebugDeviceMAC is not configured")
        if not isinstance(mac_text, str) or not mac_text.strip():
            self.skipTest("DebugDeviceMAC is empty")
        macs = list(dict.fromkeys(bytes.fromhex(value.strip().replace(":", "").replace("-", ""))
                                  for value in mac_text.split(",")))
        result = self.run_tool("127.0.0.1", self.port, "127.0.0.1")
        self.assertEqual(result.returncode, 0, result.stderr)
        for mac in macs:
            self.assertIn("Wake-on-LAN packet sent to " + mac.hex().upper(), result.stdout)
            packet, sender = self.receiver.recvfrom(1024)
            self.assertEqual(packet, b"\xff" * 6 + mac * 16)
            self.assertEqual(sender[0], "127.0.0.1")
        with self.assertRaises(socket.timeout):
            self.receiver.recvfrom(1024)

    @unittest.skipUnless(sys.platform == "win32", "uses the Windows MOSA registry setting")
    def test_missing_registry_mac_is_reported_without_sending(self):
        import winreg

        try:
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Software\Mosa") as key:
                mac_text, _ = winreg.QueryValueEx(key, "DebugDeviceMAC")
        except FileNotFoundError:
            mac_text = ""
        if not isinstance(mac_text, str) or not mac_text.strip():
            result = self.run_tool()
            self.assertNotEqual(result.returncode, 0)
            self.assertIn("DebugDeviceMAC", result.stdout)
            with self.assertRaises(socket.timeout):
                self.receiver.recvfrom(1024)
        else:
            self.skipTest("DebugDeviceMAC is configured")

    def test_invalid_mac_is_rejected_without_sending(self):
        for mac in ("invalid", "02:01:02:03:04", "00:00:00:00:00:00", "01:00:00:00:00:01", "ff:ff:ff:ff:ff:ff"):
            with self.subTest(mac=mac):
                result = self.run_tool(mac, "127.0.0.1", self.port)
                self.assertNotEqual(result.returncode, 0)
                self.assertIn("Error:", result.stdout)
                with self.assertRaises(socket.timeout):
                    self.receiver.recvfrom(1024)

    def test_invalid_network_arguments_are_rejected(self):
        for destination, port, source in (("::1", self.port, "127.0.0.1"),
                                          ("0.0.0.0", self.port, "127.0.0.1"),
                                          ("127.0.0.1", "0", "127.0.0.1"),
                                          ("127.0.0.1", self.port, "::1")):
            with self.subTest(destination=destination, port=port, source=source):
                result = self.run_tool("02:01:02:03:04:05", destination, port, source)
                self.assertNotEqual(result.returncode, 0)
                self.assertIn("Error:", result.stdout)
                with self.assertRaises(socket.timeout):
                    self.receiver.recvfrom(1024)


if __name__ == "__main__":
    unittest.main()
