# Copyright (c) MOSA Project. Licensed under the New BSD License.

import io
import json
import unittest

from qmp import request


class MonitorStream:
    def __init__(self, replies):
        self.replies = io.BytesIO(replies)
        self.sent = bytearray()

    def write(self, data):
        self.sent.extend(data)

    def readline(self):
        return self.replies.readline()


class QmpRequestTests(unittest.TestCase):
    def test_request_skips_events_and_returns_response(self):
        stream = MonitorStream(b'{"event":"READY"}\n{"return":{"value":1}}\n')
        self.assertEqual(request(stream, {"execute": "query-status"}), {"value": 1})
        self.assertEqual(json.loads(stream.sent), {"execute": "query-status"})
        self.assertTrue(stream.sent.endswith(b"\n"))

    def test_error_is_reported(self):
        stream = MonitorStream(b'{"error":{"desc":"failure"}}\n')
        with self.assertRaisesRegex(RuntimeError, "failure"):
            request(stream, {"execute": "screendump"})

    def test_closed_connection_is_reported(self):
        with self.assertRaisesRegex(RuntimeError, "closed the monitor"):
            request(MonitorStream(b""), {"execute": "query-status"})


if __name__ == "__main__":
    unittest.main()
