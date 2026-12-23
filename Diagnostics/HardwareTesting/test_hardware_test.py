import contextlib
import io
import json
import socket
import tempfile
import threading
import unittest
from pathlib import Path

import hardware_test


RUN = "0123456789abcdef0123456789abcdef"


class CollectorTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.folder = Path(self.temp.name)
        self.manifest = self.folder / "manifest.json"
        self.manifest.write_text(json.dumps({"version": 1, "run_id": RUN, "architecture": "x86"}))

    def receive(self, chunks):
        listener = socket.socket()
        listener.bind(("127.0.0.1", 0))
        listener.listen(1)
        port = listener.getsockname()[1]
        def serve():
            with listener:
                connection, _ = listener.accept()
                with connection:
                    for chunk in chunks:
                        connection.sendall(chunk)
        server = threading.Thread(target=serve)
        server.start()
        with contextlib.redirect_stdout(io.StringIO()):
            result = hardware_test.collect(self.manifest, "127.0.0.1", port, 2,
                                           self.folder / "report.json", self.folder / "serial.log")
        server.join(3)
        self.assertFalse(server.is_alive())
        report = json.loads((self.folder / "report.json").read_text())
        return result, report

    def test_fragmented_success(self):
        raw = (f"boot\nMOSA-HW-START {RUN}\nMOSA-HW-ARCH x86\n"
               f"MOSA-HW-PASS arithmetic-memory\nMOSA-HW-END {RUN}\n").encode()
        result, report = self.receive([raw[:7], raw[7:44], raw[44:]])
        self.assertTrue(result)
        self.assertEqual("passed", report["status"])
        self.assertEqual(RUN, report["run_id"])
        self.assertEqual(raw, (self.folder / "serial.log").read_bytes())

    def test_wrong_run_is_failure(self):
        result, report = self.receive([b"MOSA-HW-START 11111111111111111111111111111111\n"])
        self.assertFalse(result)
        self.assertIn("Unexpected protocol record", report["message"])

    def test_failure_record_and_incomplete_stream(self):
        result, report = self.receive([(f"MOSA-HW-START {RUN}\nMOSA-HW-ARCH x86\nMOSA-HW-FAIL arithmetic-memory\n").encode()])
        self.assertFalse(result)
        self.assertIn("FAIL", report["message"])

    def test_disconnect_before_completion(self):
        result, report = self.receive([(f"MOSA-HW-START {RUN}\n").encode()])
        self.assertFalse(result)
        self.assertIn("disconnected", report["message"])

    def test_wrong_architecture_is_failure(self):
        result, report = self.receive([(f"MOSA-HW-START {RUN}\nMOSA-HW-ARCH x64\n").encode()])
        self.assertFalse(result)
        self.assertIn("ARCH x64", report["message"])

    def test_incomplete_or_reordered_protocol_fails(self):
        result, report = self.receive([(f"MOSA-HW-START {RUN}\nMOSA-HW-END {RUN}\n").encode()])
        self.assertFalse(result)
        self.assertIn("Unexpected protocol record", report["message"])

    def test_connect_timeout_creates_failure_report(self):
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            port = sock.getsockname()[1]
        with contextlib.redirect_stdout(io.StringIO()):
            result = hardware_test.collect(self.manifest, "127.0.0.1", port, 0.1,
                                           self.folder / "report.json", self.folder / "serial.log")
        self.assertFalse(result)
        self.assertIn("timed out", json.loads((self.folder / "report.json").read_text())["message"].lower())

    def test_invalid_manifest_is_rejected(self):
        for contents in ('{"version": 1, "run_id": "bad", "architecture": "x86"}',
                         '{"version": 1, "run_id": 7, "architecture": "x86"}', '[]'):
            self.manifest.write_text(contents)
            with self.assertRaises(ValueError):
                hardware_test.collect(self.manifest, "127.0.0.1", 1234, 1,
                                      self.folder / "report.json", self.folder / "serial.log")

    def test_invalid_timeout_is_rejected(self):
        for timeout in (0, -1, float("nan"), float("inf")):
            with self.assertRaises(ValueError):
                hardware_test.collect(self.manifest, "127.0.0.1", 1234, timeout,
                                      self.folder / "report.json", self.folder / "serial.log")

    def test_existing_log_is_not_overwritten(self):
        log = self.folder / "serial.log"
        log.write_bytes(b"existing")
        with self.assertRaises(FileExistsError):
            hardware_test.collect(self.manifest, "127.0.0.1", 1234, 1, self.folder / "report.json", log)
        self.assertEqual(b"existing", log.read_bytes())


if __name__ == "__main__":
    unittest.main()
