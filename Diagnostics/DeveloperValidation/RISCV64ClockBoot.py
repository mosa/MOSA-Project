#!/usr/bin/env python3
"""Boot the RISC-V clock probe with a deterministic RTC and require success."""

import pathlib
import re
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
        "-rtc", "base=2026-01-02T03:04:05",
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
        if b"MOSA-RV64-CLOCK\n" in data or b"FAIL\n" in data:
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
def field(name):
    match = re.search(rf"clock {re.escape(name)} value=(\d+)", text)
    return int(match.group(1)) if match else None

values = tuple(field(name) for name in ("rtc.year", "rtc.month", "rtc.day", "rtc.hour", "rtc.minute", "rtc.second"))
if "MOSA-RV64-CLOCK" not in text or "FAIL" in text or values[:5] != (2026, 1, 2, 3, 4) or values[5] is None or not 5 <= values[5] <= 15:
    raise SystemExit(1)
