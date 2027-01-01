#!/usr/bin/env python3
"""Inject QMP keyboard/pointer events into a RISC-V VirtIO input probe."""

import json
import pathlib
import select
import socket
import subprocess
import sys
import time

image = pathlib.Path(sys.argv[1])
output = pathlib.Path(sys.argv[2])
output.mkdir(parents=True, exist_ok=True)
log = output / "serial.log"
qmp_path = output / "qmp.sock"
for stale in (log, qmp_path):
    stale.unlink(missing_ok=True)
process = subprocess.Popen(
    [
        "qemu-system-riscv64", "-M", "virt", "-m", "128M", "-smp", "1",
        "-display", "none", "-serial", "stdio", "-no-reboot", "-kernel", str(image),
        "-global", "virtio-mmio.force-legacy=off",
        "-device", "virtio-keyboard-device,id=mosa-kbd,bus=virtio-mmio-bus.0",
        "-device", "virtio-mouse-device,id=mosa-mouse,bus=virtio-mmio-bus.1",
        "-qmp", f"unix:{qmp_path},server=on,wait=off",
    ],
    stdin=subprocess.DEVNULL,
    stdout=subprocess.PIPE,
    stderr=subprocess.STDOUT,
)
data = bytearray()
qmp = None
stream = None

def read_available(timeout=0.1):
    ready, _, _ = select.select([process.stdout], [], [], timeout)
    if ready:
        chunk = process.stdout.read1(4096)
        if chunk:
            data.extend(chunk)
            return True
    return False

def command(name, arguments=None):
    request = {"execute": name}
    if arguments is not None:
        request["arguments"] = arguments
    stream.write(json.dumps(request).encode() + b"\r\n")
    while True:
        line = stream.readline()
        if not line:
            raise RuntimeError("QMP closed unexpectedly")
        response = json.loads(line)
        if "return" in response or "error" in response:
            if "error" in response:
                raise RuntimeError(f"QMP {name}: {response['error']}")
            return response.get("return")

def key(*qcodes):
    command("send-key", {"keys": [{"type": "qcode", "data": code} for code in qcodes], "hold-time": 80})

try:
    deadline = time.monotonic() + 40
    while time.monotonic() < deadline and b"MOSA-RV64-INPUT-READY\n" not in data and b"FAIL\n" not in data:
        read_available()
        if qmp is None and qmp_path.exists():
            try:
                qmp = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
                qmp.connect(str(qmp_path))
                stream = qmp.makefile("rwb", buffering=0)
                greeting = stream.readline()
                if b"QMP" not in greeting:
                    raise RuntimeError("Invalid QMP greeting")
                command("qmp_capabilities")
            except (FileNotFoundError, ConnectionRefusedError):
                qmp.close()
                qmp = stream = None
    text = data.decode(errors="replace")
    if "MOSA-RV64-INPUT-READY" not in text or "FAIL" in text:
        raise SystemExit(1)
    if stream is None:
        raise SystemExit("QMP unavailable")

    key("a")
    key("shift", "a")
    command("input-send-event", {"events": [
        {"type": "rel", "data": {"axis": "x", "value": 25}},
        {"type": "rel", "data": {"axis": "y", "value": 15}},
    ]})
    command("input-send-event", {"events": [
        {"type": "btn", "data": {"button": "left", "down": True}},
    ]})
    deadline = time.monotonic() + 5
    while time.monotonic() < deadline and b"pointer.state value=1" not in data:
        read_available()
    command("input-send-event", {"events": [
        {"type": "btn", "data": {"button": "left", "down": False}},
    ]})
    deadline = time.monotonic() + 5
    while time.monotonic() < deadline and data.count(b"pointer.state value=0") < 2:
        read_available()
    key("q")
    deadline = time.monotonic() + 10
    while time.monotonic() < deadline and b"MOSA-RV64-INPUT-PASS\n" not in data:
        read_available()
finally:
    if process.poll() is None:
        process.terminate()
        try:
            process.wait(timeout=3)
        except subprocess.TimeoutExpired:
            process.kill()
            process.wait()
    if stream is not None:
        stream.close()
    if qmp is not None:
        qmp.close()
    log.write_bytes(data)

text = data.decode(errors="replace")
print(text[text.find("MOSA BareMetal"):])
required = ["MOSA-RV64-INPUT-READY", "MOSA-RV64-INPUT-PASS", "key.character value=97", "key.character value=65", "key.shift value=1", "pointer.x value=345", "pointer.y value=255", "pointer.state value=1", "pointer.state value=0"]
if any(marker not in text for marker in required) or "FAIL" in text or "riscv64.trap" in text:
    raise SystemExit(1)
