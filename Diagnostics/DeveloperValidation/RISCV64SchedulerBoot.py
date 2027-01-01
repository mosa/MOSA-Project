#!/usr/bin/env python3
"""Boot the single-hart RISC-V scheduler probe and require its success marker."""

import pathlib
import select
import subprocess
import sys
import time

image = pathlib.Path(sys.argv[1])
log = pathlib.Path(sys.argv[2])
process = subprocess.Popen(
    [
        "qemu-system-riscv64", "-M", "virt", "-m", "128M", "-smp", "1",
        "-display", "none", "-serial", "stdio", "-no-reboot", "-kernel", str(image),
    ],
    stdin=subprocess.DEVNULL,
    stdout=subprocess.PIPE,
    stderr=subprocess.STDOUT,
)
data = bytearray()
deadline = time.monotonic() + 20
finished_at = None
try:
    while time.monotonic() < deadline:
        ready, _, _ = select.select([process.stdout], [], [], 0.2)
        if not ready:
            if process.poll() is not None:
                break
            continue
        chunk = process.stdout.read1(4096)
        if not chunk:
            break
        data.extend(chunk)
        if b"MOSA-RV64-SCHEDULER\n" in data or b"FAIL\n" in data:
            if finished_at is None:
                finished_at = time.monotonic()
        if finished_at is not None and time.monotonic() - finished_at > 1:
            break
finally:
    if process.poll() is None:
        process.terminate()
        try:
            process.wait(timeout=3)
        except subprocess.TimeoutExpired:
            process.kill()
            process.wait()
    log.write_bytes(data)

text = data.decode(errors="replace")
print(text[text.find("MOSA BareMetal"):])
if "MOSA-RV64-SCHEDULER" not in text or "FAIL" in text:
    raise SystemExit(1)
