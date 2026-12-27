# Copyright (c) MOSA Project. Licensed under the New BSD License.

"""Shared QEMU monitor request handling for diagnostic scripts."""

import json


def request(stream, message):
    stream.write((json.dumps(message) + "\n").encode())
    while True:
        line = stream.readline()
        if not line:
            raise RuntimeError("QEMU closed the monitor connection")
        reply = json.loads(line)
        if "error" in reply:
            raise RuntimeError("QMP error: " + str(reply["error"]))
        if "return" in reply:
            return reply["return"]
