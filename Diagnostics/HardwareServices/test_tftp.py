# Copyright (c) MOSA Project. Licensed under the New BSD License.

import os
import pathlib
import socket
import subprocess
import tempfile
import time
import unittest

DLL = pathlib.Path(os.environ.get("MOSA_HARDWARE_SERVICES_DLL", pathlib.Path(__file__).resolve().parents[2] / "bin" / "Mosa.Tool.HardwareServices.dll"))


def udp_port():
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as sock:
        sock.bind(("127.0.0.1", 0))
        return sock.getsockname()[1]


class TftpTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.root = pathlib.Path(self.directory.name)
        self.port = udp_port()
        self.output_path = self.root / "server.log"
        self.output = self.output_path.open("wb")
        self.process = subprocess.Popen(["dotnet", str(DLL), "tftp", "127.0.0.1", str(self.port), str(self.root)],
                                        stdout=self.output, stderr=subprocess.PIPE)
        self.socket = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
        self.socket.bind(("127.0.0.1", 0))
        self.socket.settimeout(0.25)

    def tearDown(self):
        self.socket.close()
        self.process.terminate()
        self.process.communicate(timeout=10)
        self.output.close()
        self.directory.cleanup()

    def request(self, name, suffix=b"octet\0"):
        request = b"\x00\x01" + name.encode() + b"\0" + suffix
        deadline = time.monotonic() + 8
        while time.monotonic() < deadline:
            if self.process.poll() is not None:
                self.fail(f"TFTP server exited: {self.process.stderr.read().decode(errors='replace')}")
            self.socket.sendto(request, ("127.0.0.1", self.port))
            try:
                return self.socket.recvfrom(1024)
            except (socket.timeout, ConnectionResetError):
                pass
        self.fail("TFTP server did not respond")

    def test_multiblock_download_with_unsupported_option(self):
        content = bytes(range(256)) * 8
        (self.root / "boot.bin").write_bytes(content)
        packet, peer = self.request("boot.bin", b"octet\0blksize\0" b"1024\0")
        result = bytearray()
        block = 1
        while True:
            self.assertEqual(packet[:4], b"\0\x03" + block.to_bytes(2, "big"))
            result += packet[4:]
            self.socket.sendto(b"\0\x04" + block.to_bytes(2, "big"), peer)
            if len(packet) < 516:
                break
            packet, next_peer = self.socket.recvfrom(1024)
            self.assertEqual(peer, next_peer)
            block += 1
        self.assertEqual(bytes(result), content)
        self.assertEqual(block, 5)

    def test_legacy_request_uses_512_byte_blocks(self):
        content = b"x" * 513
        (self.root / "boot.bin").write_bytes(content)
        first, peer = self.request("boot.bin")
        self.assertEqual(first, b"\0\x03\0\x01" + content[:512])
        self.socket.sendto(b"\0\x04\0\x01", peer)
        second, second_peer = self.socket.recvfrom(1024)
        self.assertEqual(second_peer, peer)
        self.assertEqual(second, b"\0\x03\0\x02" + content[512:])
        self.socket.sendto(b"\0\x04\0\x02", peer)

    def test_retransmits_unacknowledged_block(self):
        (self.root / "boot.bin").write_bytes(b"abc")
        first, peer = self.request("boot.bin")
        self.socket.settimeout(4)
        retry, retry_peer = self.socket.recvfrom(1024)
        self.assertEqual((retry, retry_peer), (first, peer))
        self.socket.sendto(b"\0\x04\0\x01", peer)

    def test_progress_reports_acknowledged_blocks(self):
        size = 1024 * 512 + 1
        (self.root / "boot.bin").write_bytes(b"x" * size)
        packet, peer = self.request("boot.bin")
        for block in range(1, 1026):
            self.assertEqual(packet[:4], b"\0\x03" + block.to_bytes(2, "big"))
            self.socket.sendto(b"\0\x04" + block.to_bytes(2, "big"), peer)
            if block < 1025:
                packet, next_peer = self.socket.recvfrom(1024)
                self.assertEqual(peer, next_peer)
        deadline = time.monotonic() + 5
        output = ""
        while time.monotonic() < deadline:
            output = self.output_path.read_text(errors="replace")
            if "completed:" in output:
                break
            time.sleep(0.05)
        self.assertIn(f"512 of {size} bytes, 1 blocks acknowledged, 0.09% of bytes", output)
        self.assertRegex(output, r"512 of 524289 bytes, 1 blocks acknowledged, 0\.09% of bytes, [\d.]+ seconds elapsed, ETA unavailable\.")
        self.assertRegex(output, r"524288 of 524289 bytes, 1024 blocks acknowledged, 99\.99% of bytes, [\d.]+ seconds elapsed, ETA \d+ seconds\.")
        self.assertIn(f"completed: {size} bytes, 1025 blocks acknowledged", output)

    def test_path_traversal_is_denied(self):
        packet, _ = self.request("../outside.bin")
        self.assertEqual(packet[:2], b"\0\x05")

    def test_missing_file_is_error(self):
        packet, _ = self.request("missing.bin")
        self.assertEqual(packet[:2], b"\0\x05")


if __name__ == "__main__":
    unittest.main()
