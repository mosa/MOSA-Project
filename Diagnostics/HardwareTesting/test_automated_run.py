import contextlib
import hashlib
import io
import json
import socket
import sys
import tempfile
import threading
import time
import unittest
from pathlib import Path
from types import SimpleNamespace

import hardware_test


RUN = "0123456789abcdef0123456789abcdef"


class AutomatedRunTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.folder = Path(self.temp.name)
        image = self.folder / "disk.img"
        image.write_bytes(b"test image")
        self.manifest = self.folder / "manifest.json"
        self.manifest.write_text(json.dumps({"version": 1, "run_id": RUN, "architecture": "x86",
                                             "image": "disk.img", "sha256": hashlib.sha256(image.read_bytes()).hexdigest()}))
        self.deployed = self.folder / "deployed"
        self.restarted = self.folder / "restarted"
        self.config = self.folder / "config.json"
        self.config.write_text(json.dumps({
            "deploy": [sys.executable, "-c", "import pathlib,sys; pathlib.Path(sys.argv[2]).write_bytes(pathlib.Path(sys.argv[1]).read_bytes())", "{image}", str(self.deployed)],
            "restart": [sys.executable, "-c", "import pathlib,sys; pathlib.Path(sys.argv[1]).write_text('restarted')", str(self.restarted)]
        }))
        self.args = SimpleNamespace(manifest=self.manifest, config=self.config, host="127.0.0.1", port=1,
                                    timeout=5, command_timeout=3, report=self.folder / "report.json",
                                    log=self.folder / "serial.log")

    def test_deploy_connect_restart_and_collect(self):
        listener = socket.socket()
        listener.bind(("127.0.0.1", 0))
        listener.listen(1)
        self.args.port = listener.getsockname()[1]
        observed = []
        def server():
            with listener:
                connection, _ = listener.accept()
                with connection:
                    observed.append(self.deployed.exists())
                    deadline = time.monotonic() + 4
                    while not self.restarted.exists() and time.monotonic() < deadline:
                        time.sleep(0.01)
                    if self.restarted.exists():
                        connection.sendall((f"MOSA-HW-START {RUN}\nMOSA-HW-ARCH x86\n"
                                            f"MOSA-HW-PASS arithmetic-memory\nMOSA-HW-END {RUN}\n").encode())
        thread = threading.Thread(target=server)
        thread.start()
        with contextlib.redirect_stdout(io.StringIO()):
            result = hardware_test.run_automated(self.args)
        thread.join(5)
        self.assertFalse(thread.is_alive())
        self.assertTrue(result)
        self.assertEqual([True], observed)
        self.assertTrue(self.restarted.exists())
        self.assertEqual(b"test image", self.deployed.read_bytes())
        self.assertEqual("passed", json.loads(self.args.report.read_text())["status"])
        self.assertIn(b"MOSA-HW-END", self.args.log.read_bytes())

    def test_deploy_failure_never_restarts(self):
        self.config.write_text(json.dumps({"deploy": [sys.executable, "-c", "import sys; sys.exit(7)", "{image}"],
                                           "restart": [sys.executable, "-c", "pass"]}))
        with contextlib.redirect_stdout(io.StringIO()):
            result = hardware_test.run_automated(self.args)
        self.assertFalse(result)
        self.assertFalse(self.restarted.exists())
        report = json.loads(self.args.report.read_text())
        self.assertEqual("failed", report["status"])
        self.assertIn("deployment command exited with code 7", report["message"])

    def test_connection_failure_never_restarts(self):
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            self.args.port = sock.getsockname()[1]
        self.args.timeout = 0.3
        with contextlib.redirect_stdout(io.StringIO()):
            result = hardware_test.run_automated(self.args)
        self.assertFalse(result)
        self.assertTrue(self.deployed.exists())
        self.assertFalse(self.restarted.exists())
        self.assertEqual("failed", json.loads(self.args.report.read_text())["status"])

    def test_restart_failure_is_reported(self):
        config = json.loads(self.config.read_text())
        config["restart"] = [sys.executable, "-c", "import sys; sys.exit(9)"]
        self.config.write_text(json.dumps(config))
        listener = socket.socket()
        listener.bind(("127.0.0.1", 0))
        listener.listen(1)
        self.args.port = listener.getsockname()[1]
        def server():
            with listener:
                connection, _ = listener.accept()
                with connection:
                    connection.recv(1)
        thread = threading.Thread(target=server)
        thread.start()
        with contextlib.redirect_stdout(io.StringIO()):
            result = hardware_test.run_automated(self.args)
        thread.join(5)
        self.assertFalse(thread.is_alive())
        self.assertFalse(result)
        self.assertIn("restart command exited with code 9", json.loads(self.args.report.read_text())["message"])

    def test_deploy_timeout_never_restarts(self):
        self.config.write_text(json.dumps({"deploy": [sys.executable, "-c", "import time; time.sleep(10)", "{image}"],
                                           "restart": [sys.executable, "-c", "pass"]}))
        self.args.command_timeout = 0.3
        with contextlib.redirect_stdout(io.StringIO()):
            result = hardware_test.run_automated(self.args)
        self.assertFalse(result)
        self.assertFalse(self.restarted.exists())
        self.assertIn("deployment command timed out", json.loads(self.args.report.read_text())["message"])

    def test_existing_report_prevents_deployment(self):
        self.args.report.write_text("existing")
        with self.assertRaises(FileExistsError):
            hardware_test.run_automated(self.args)
        self.assertFalse(self.deployed.exists())
        self.assertEqual("existing", self.args.report.read_text())

    def test_modified_image_is_rejected(self):
        (self.folder / "disk.img").write_bytes(b"changed")
        with self.assertRaises(ValueError):
            hardware_test.run_automated(self.args)
        self.assertFalse(self.deployed.exists())


if __name__ == "__main__":
    unittest.main()
