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
        self.socket.setsockopt(socket.SOL_SOCKET, socket.SO_RCVBUF, 1024 * 1024)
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
        packet, peer = self.request("boot.bin", b"octet\0unknown\0" b"1024\0")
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

    def test_negotiates_block_size_and_sends_terminal_empty_block(self):
        content = bytes(range(256)) * 8
        (self.root / "boot.bin").write_bytes(content)
        packet, peer = self.request("boot.bin", b"octet\0BLKSIZE\0" b"1024\0tsize\0" b"0\0")
        self.assertEqual(packet, b"\0\x06blksize\0" b"1024\0tsize\0" b"2048\0")
        self.socket.sendto(b"\0\x04\0\0", peer)
        for block, data in ((1, content[:1024]), (2, content[1024:]), (3, b"")):
            packet, next_peer = self.socket.recvfrom(2048)
            self.assertEqual(next_peer, peer)
            self.assertEqual(packet, b"\0\x03" + block.to_bytes(2, "big") + data)
            self.socket.sendto(b"\0\x04" + block.to_bytes(2, "big"), peer)

    def test_caps_large_block_size_and_supports_small_blocks(self):
        (self.root / "boot.bin").write_bytes(b"abc")
        for requested, agreed in (("65464", "32768"), ("8", "8"), ("512", "512")):
            with self.subTest(requested=requested):
                packet, peer = self.request("boot.bin", b"octet\0blksize\0" + requested.encode() + b"\0")
                self.assertEqual(packet, b"\0\x06blksize\0" + agreed.encode() + b"\0")
                self.socket.sendto(b"\0\x04\0\0", peer)
                data, data_peer = self.socket.recvfrom(2048)
                self.assertEqual((data, data_peer), (b"\0\x03\0\x01abc", peer))
                self.socket.sendto(b"\0\x04\0\x01", peer)

    def test_invalid_or_duplicate_block_size_returns_option_error(self):
        (self.root / "boot.bin").write_bytes(b"abc")
        for option in (b"7", b"65465", b"-1", b"+8", b"8x", b"999999999999999999999"):
            with self.subTest(option=option):
                packet, _ = self.request("boot.bin", b"octet\0blksize\0" + option + b"\0")
                self.assertEqual(packet[:4], b"\0\x05\0\x08")
        packet, _ = self.request("boot.bin", b"octet\0blksize\0" b"512\0BLKSIZE\0" b"1024\0")
        self.assertEqual(packet[:4], b"\0\x05\0\x08")

    def test_windowed_large_blocks_partial_ack_and_final_empty_block(self):
        content = bytes(range(256)) * 384
        (self.root / "boot.bin").write_bytes(content)
        options = b"octet\0windowsize\0" b"4\0blksize\0" b"32768\0tsize\0" b"0\0unknown\0x\0"
        packet, peer = self.request("boot.bin", options)
        self.assertEqual(packet, b"\0\x06blksize\0" b"32768\0windowsize\0" b"4\0tsize\0" b"98304\0")
        self.socket.sendto(b"\0\x04\0\0", peer)
        for number in range(1, 5):
            packet, sender = self.socket.recvfrom(65536)
            self.assertEqual(sender, peer)
            expected = content[(number - 1) * 32768:number * 32768]
            self.assertEqual(packet, b"\0\x03" + number.to_bytes(2, "big") + expected)
        self.socket.sendto(b"\0\x04\0\x02", peer)
        for number in (3, 4):
            packet, sender = self.socket.recvfrom(65536)
            self.assertEqual(sender, peer)
            self.assertEqual(packet, b"\0\x03" + number.to_bytes(2, "big") + content[(number - 1) * 32768:number * 32768])
        self.socket.sendto(b"\0\x04\0\x04", peer)

    def test_window_retry_and_wrong_transfer_id(self):
        (self.root / "boot.bin").write_bytes(b"abcdefghijklmnopq")
        packet, peer = self.request("boot.bin", b"octet\0blksize\0" b"8\0windowsize\0" b"2\0")
        self.assertEqual(packet, b"\0\x06blksize\0" b"8\0windowsize\0" b"2\0")
        self.socket.sendto(b"\0\x04\0\0", peer)
        first = [self.socket.recvfrom(1024)[0] for _ in range(2)]
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as other:
            other.bind(("127.0.0.1", 0))
            other.settimeout(1)
            other.sendto(b"\0\x04\0\x02", peer)
            error, _ = other.recvfrom(1024)
            self.assertEqual(error[:4], b"\0\x05\0\x05")
        self.socket.settimeout(4)
        retry = [self.socket.recvfrom(1024)[0] for _ in range(2)]
        self.assertEqual(first, retry)
        self.socket.sendto(b"\0\x04\0\x02", peer)
        last, _ = self.socket.recvfrom(1024)
        self.assertEqual(last, b"\0\x03\0\x03q")
        self.socket.sendto(b"\0\x04\0\x03", peer)

    def test_option_validation_and_empty_file(self):
        (self.root / "empty").write_bytes(b"")
        for option in (b"windowsize\0" b"0\0", b"windowsize\0" b"65536\0", b"tsize\0" b"1\0", b"tsize\0" b"0\0TSIZE\0" b"0\0", b"unknown\0x\0UNKNOWN\0y\0"):
            with self.subTest(option=option):
                packet, _ = self.request("empty", b"octet\0" + option)
                self.assertEqual(packet[:4], b"\0\x05\0\x08")
        packet, peer = self.request("empty", b"octet\0WINDOWSIZE\0" b"65535\0TSIZE\0" b"0\0")
        self.assertEqual(packet, b"\0\x06windowsize\0" b"16\0tsize\0" b"0\0")
        self.socket.sendto(b"\0\x04\0\0", peer)
        packet, _ = self.socket.recvfrom(1024)
        self.assertEqual(packet, b"\0\x03\0\x01")
        self.socket.sendto(b"\0\x04\0\x01", peer)

    def test_window_block_number_rollover(self):
        content = b"abcdefgh" * 65536 + b"z"
        (self.root / "boot.bin").write_bytes(content)
        packet, peer = self.request("boot.bin", b"octet\0blksize\0" b"8\0windowsize\0" b"16\0")
        self.assertEqual(packet, b"\0\x06blksize\0" b"8\0windowsize\0" b"16\0")
        self.socket.sendto(b"\0\x04\0\0", peer)
        self.socket.settimeout(4)
        for start in range(1, 65538, 16):
            for number in range(start, min(start + 16, 65538)):
                packet, _ = self.socket.recvfrom(1024)
                self.assertEqual(packet, b"\0\x03" + (number & 65535).to_bytes(2, "big") + content[(number - 1) * 8:number * 8])
            last = min(start + 15, 65537) & 65535
            self.socket.sendto(b"\0\x04" + last.to_bytes(2, "big"), peer)

    def test_retransmits_option_ack_and_waits_for_ack_zero(self):
        (self.root / "boot.bin").write_bytes(b"abc")
        first, peer = self.request("boot.bin", b"octet\0blksize\0" b"1024\0")
        self.assertEqual(first, b"\0\x06blksize\0" b"1024\0")
        self.socket.sendto(b"\0\x04\0\x01", peer)
        self.socket.settimeout(4)
        retry, retry_peer = self.socket.recvfrom(2048)
        self.assertEqual((retry, retry_peer), (first, peer))
        self.socket.sendto(b"\0\x04\0\0", peer)
        packet, data_peer = self.socket.recvfrom(2048)
        self.assertEqual((packet, data_peer), (b"\0\x03\0\x01abc", peer))
        self.socket.sendto(b"\0\x04\0\x01", peer)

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
