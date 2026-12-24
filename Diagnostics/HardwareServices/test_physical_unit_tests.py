# Copyright (c) MOSA Project. Licensed under the New BSD License.

import argparse
import pathlib
import queue
import tempfile
import unittest
from unittest import mock

import physical_unit_tests as physical


class FakeProcess:
    def __init__(self):
        self.returncode = None

    def poll(self):
        return self.returncode


class FakeReader:
    def join(self, timeout=None):
        pass


class PhysicalUnitTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = pathlib.Path(self.temp.name)
        for name in ("ipxe", "memdisk", "tool", "runner"):
            (self.root / name).write_bytes(name.encode())
        self.args = argparse.Namespace(address="192.0.2.1", mac="02:01:02:03:04:05", serial_port=4000,
                                       timeout=300, compile_timeout=60, filter="SomeTest.Method", com="COM3",
                                       optimization=0, ipxe=self.root / "ipxe", memdisk=self.root / "memdisk",
                                       tool=self.root / "tool", runner=self.root / "runner", output=self.root / "run")

    def test_orders_services_stages_image_and_logs_text(self):
        started = []
        stopped = []
        processes = {}

        class FakeService:
            def __init__(self, name, args, messages):
                self.name = name
                self.process = FakeProcess()
                self.reader = FakeReader()
                processes[name] = self.process
                started.append((name, args))
                if name == "serial":
                    messages.put((name, "waiting for one TCP client"))
                elif name == "tests":
                    image = pathlib.Path(args[args.index("-image") + 1])
                    image.write_bytes(b"boot image")
                    messages.put((name, "Physical unit-test image ready: " + str(image)))
                    messages.put(("serial", "Serial client connected"))
                elif name == "tftp":
                    messages.put((name, "TFTP listening"))
                else:
                    messages.put((name, "ProxyDHCP listening"))
                    if name == "dhcp-4011":
                        processes["tests"].returncode = 0

            def stop(self):
                stopped.append(self.name)

        with mock.patch.object(physical, "Service", FakeService):
            physical.run(self.args)

        self.assertEqual([name for name, _ in started], ["serial", "tests", "tftp", "dhcp-67", "dhcp-4011"])
        self.assertEqual(stopped, ["dhcp-4011", "dhcp-67", "tftp", "tests", "serial"])
        self.assertEqual((self.args.output / "pxe" / "unit-tests.img").read_bytes(), b"boot image")
        self.assertIn("initrd unit-tests.img", (self.args.output / "pxe" / "boot.ipxe").read_text())
        log = (self.args.output / "session.log").read_text()
        self.assertIn("[serial] Serial client connected", log)
        self.assertIn("[physical] Unit-test runner reported success.", log)
        self.assertTrue(all("shelly" not in args and "wake" not in args for _, args in started))

    def test_missing_image_never_starts_pxe_and_stops_owned_processes(self):
        started = []
        stopped = []

        class FakeService:
            def __init__(self, name, args, messages):
                self.name = name
                self.process = FakeProcess()
                started.append(name)
                messages.put((name, "waiting for one TCP client" if name == "serial" else "Physical unit-test image ready:"))

            def stop(self):
                stopped.append(self.name)

        with mock.patch.object(physical, "Service", FakeService):
            with self.assertRaisesRegex(RuntimeError, "missing or empty"):
                physical.run(self.args)
        self.assertEqual(started, ["serial", "tests"])
        self.assertEqual(stopped, ["tests", "serial"])
        self.assertIn("missing or empty", (self.args.output / "session.log").read_text())

    def test_invalid_mac_fails_before_creating_directory(self):
        self.args.mac = "ff:ff:ff:ff:ff:ff"
        with self.assertRaisesRegex(ValueError, "unicast"):
            physical.run(self.args)
        self.assertFalse(self.args.output.exists())

    def test_existing_run_directory_is_not_overwritten(self):
        self.args.output.mkdir()
        marker = self.args.output / "existing"
        marker.write_text("preserve")
        with self.assertRaises(FileExistsError):
            physical.run(self.args)
        self.assertEqual(marker.read_text(), "preserve")

    def test_exited_process_before_ready_is_error(self):
        service = mock.Mock()
        service.name = "serial"
        service.process.poll.return_value = 1
        service.process.returncode = 1
        with self.assertRaisesRegex(RuntimeError, "serial exited before readiness"):
            physical.wait_for(queue.Queue(), [service], "serial", "ready", 1, lambda line: None)


if __name__ == "__main__":
    unittest.main()
