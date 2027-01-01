#!/usr/bin/env python3
"""Boot RISC-V Nova ramfb, require graphical markers, and capture a QMP screenshot."""

import json
import os
import pathlib
import select
import socket
import subprocess
import sys
import time

image = pathlib.Path(sys.argv[1])
output = pathlib.Path(sys.argv[2])
memory = sys.argv[3] if len(sys.argv) > 3 else "256"
full_desktop = len(sys.argv) <= 4 or sys.argv[4] != "wallpaper-only"
output.mkdir(parents=True, exist_ok=True)
log = output / "serial.log"
screenshot = output / "screen.ppm"
qmp_path = output / "qmp.sock"
for stale in (qmp_path, screenshot):
    try:
        stale.unlink()
    except FileNotFoundError:
        pass

process = subprocess.Popen(
    [
        "qemu-system-riscv64", "-M", "virt", "-m", memory + "M", "-smp", "1",
        "-display", "none", "-serial", "stdio", "-no-reboot", "-device", "ramfb",
        "-qmp", f"unix:{qmp_path},server=on,wait=off", "-kernel", str(image),
    ],
    stdin=subprocess.DEVNULL,
    stdout=subprocess.PIPE,
    stderr=subprocess.STDOUT,
)
data = bytearray()
qmp = None
try:
    deadline = time.monotonic() + 60
    while time.monotonic() < deadline and qmp is None:
        ready, _, _ = select.select([process.stdout], [], [], 0.1)
        if ready:
            chunk = process.stdout.read1(4096)
            if chunk:
                data.extend(chunk)
        if qmp_path.exists():
            candidate = socket.socket(socket.AF_UNIX)
            candidate.settimeout(2)
            try:
                candidate.connect(str(qmp_path))
                qmp = candidate
            except OSError:
                candidate.close()
        if process.poll() is not None:
            raise SystemExit(f"QEMU exited early with status {process.returncode}")
    if qmp is None:
        raise SystemExit("QMP did not become available")

    stream = qmp.makefile("rwb", buffering=0)
    greeting = json.loads(stream.readline())
    if "QMP" not in greeting:
        raise SystemExit("Invalid QMP greeting")

    def command(name, arguments=None):
        request = {"execute": name}
        if arguments is not None:
            request["arguments"] = arguments
        stream.write((json.dumps(request) + "\n").encode())
        while True:
            line = stream.readline()
            if not line:
                raise SystemExit("QMP closed unexpectedly")
            response = json.loads(line)
            if "error" in response:
                raise SystemExit(f"QMP {name} failed: {response['error']}")
            if "return" in response:
                return response["return"]

    command("qmp_capabilities")
    required = b'display.backend backend="ramfb"'
    if full_desktop:
        required = b"desktop.frame.presented"
    while time.monotonic() < deadline and required not in data:
        ready, _, _ = select.select([process.stdout], [], [], 0.2)
        if ready:
            chunk = process.stdout.read1(4096)
            if chunk:
                data.extend(chunk)
        if process.poll() is not None:
            break
    if required not in data:
        raise SystemExit(f"Missing graphical marker {required!r}")

    command("screendump", {"filename": str(screenshot)})
finally:
    if qmp is not None:
        qmp.close()
    if process.poll() is None:
        process.terminate()
        try:
            process.wait(timeout=3)
        except subprocess.TimeoutExpired:
            process.kill()
            process.wait()
    remainder = process.stdout.read()
    if remainder:
        data.extend(remainder)
    log.write_bytes(data)

text = data.decode(errors="replace")
print(text[text.find("MOSA BareMetal"):])
for failure in ("ramfb.configuration_failed", "page_frame.allocation_failed", "##KILL##", "riscv64.trap"):
    if failure in text:
        raise SystemExit(f"ramfb validation found {failure}")
if not screenshot.exists():
    raise SystemExit("QMP did not produce a screenshot")
raw = screenshot.read_bytes()
header, pixels = raw.split(b"\n255\n", 1)
if not header.startswith(b"P6\n640 480"):
    raise SystemExit("Unexpected ramfb screenshot geometry")
if len(pixels) != 640 * 480 * 3:
    raise SystemExit("Truncated ramfb screenshot")
colors = {pixels[offset:offset + 3] for offset in range(0, len(pixels), 3)}
if len(colors) < 16:
    raise SystemExit(f"Screenshot has only {len(colors)} colors; graphical output is missing")
print(f"RISC-V ramfb validation passed: 640x480, {len(colors)} colors, {screenshot}")
