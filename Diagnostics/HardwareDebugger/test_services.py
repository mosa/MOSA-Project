# Copyright (c) MOSA Project. Licensed under the New BSD License.

import http.server
import json
import pathlib
import subprocess
import threading
import unittest

DLL = pathlib.Path(__file__).resolve().parents[2] / "bin" / "Mosa.Tool.HardwareDebugger.dll"


class FakeShelly(http.server.BaseHTTPRequestHandler):
    state = False
    requests = []
    failure = None
    malformed = False
    ignore_set = False

    def log_message(self, format, *args):
        pass

    def do_POST(self):
        request = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
        type(self).requests.append((self.path, request))
        if self.failure:
            self.send_response(self.failure)
            self.end_headers()
            return
        if request["method"] == "Switch.Set":
            previous = type(self).state
            if not self.ignore_set:
                type(self).state = request["params"]["on"]
            result = {"was_on": previous}
        else:
            result = {"output": type(self).state}
        body = json.dumps({"id": "invalid" if self.malformed else 1, "result": result}).encode()
        self.send_response(200)
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)


class ShellyTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        if not DLL.is_file():
            raise RuntimeError("Build Mosa.Tool.HardwareDebugger.csproj before running tests")
        cls.server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), FakeShelly)
        cls.thread = threading.Thread(target=cls.server.serve_forever, daemon=True)
        cls.thread.start()
        cls.url = f"http://127.0.0.1:{cls.server.server_port}/"

    @classmethod
    def tearDownClass(cls):
        cls.server.shutdown()
        cls.server.server_close()
        cls.thread.join()

    def setUp(self):
        FakeShelly.state = False
        FakeShelly.requests = []
        FakeShelly.failure = None
        FakeShelly.malformed = False
        FakeShelly.ignore_set = False

    def run_tool(self, *args):
        return subprocess.run(["dotnet", str(DLL), *args], capture_output=True, text=True, timeout=15)

    def test_status_on_off(self):
        for action, expected in (("status", "off"), ("on", "on"), ("off", "off")):
            result = self.run_tool("shelly", self.url, action)
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertIn(f"switch 0: {expected}", result.stdout)
        self.assertEqual([r[1]["method"] for r in FakeShelly.requests],
                         ["Switch.GetStatus", "Switch.Set", "Switch.GetStatus", "Switch.Set", "Switch.GetStatus"])
        self.assertTrue(all(path == "/rpc" for path, _ in FakeShelly.requests))

    def test_http_failure_is_reported(self):
        FakeShelly.failure = 401
        result = self.run_tool("shelly", self.url, "on")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("HTTP 401", result.stdout)
        self.assertEqual(len(FakeShelly.requests), 1)

    def test_invalid_rpc_response_is_reported(self):
        FakeShelly.malformed = True
        result = self.run_tool("shelly", self.url, "status")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("invalid response", result.stdout)

    def test_unachieved_switch_state_fails(self):
        FakeShelly.ignore_set = True
        result = self.run_tool("shelly", self.url, "on")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("did not reach", result.stdout)

    def test_invalid_action_does_not_send_request(self):
        result = self.run_tool("shelly", self.url, "cycle")
        self.assertNotEqual(result.returncode, 0)
        self.assertEqual(FakeShelly.requests, [])


if __name__ == "__main__":
    unittest.main()
