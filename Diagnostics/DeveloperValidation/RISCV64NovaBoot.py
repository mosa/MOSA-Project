#!/usr/bin/env python3
"""Boot RISC-V Nova, exit its shell, and require QEMU poweroff."""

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
    stdin=subprocess.PIPE,
    stdout=subprocess.PIPE,
    stderr=subprocess.STDOUT,
)
data = bytearray()
deadline = time.monotonic() + 30
sent = False
shutdown_deadline = None
exit_code = None
try:
    while time.monotonic() < deadline:
        if shutdown_deadline is not None and time.monotonic() >= shutdown_deadline:
            break
        ready, _, _ = select.select([process.stdout], [], [], 0.2)
        if ready:
            chunk = process.stdout.read1(4096)
            if chunk:
                data.extend(chunk)
        if not sent and b"MOSA Shell" in data:
            process.stdin.write(b"quit\n")
            process.stdin.flush()
            sent = True
        if sent and b"Shutting down..." in data and shutdown_deadline is None:
            shutdown_deadline = time.monotonic() + 5
        exit_code = process.poll()
        if exit_code is not None:
            while True:
                ready, _, _ = select.select([process.stdout], [], [], 0)
                if not ready:
                    break
                chunk = process.stdout.read1(4096)
                if not chunk:
                    break
                data.extend(chunk)
            break
finally:
    if process.poll() is None:
        process.terminate()
        try:
            process.wait(timeout=3)
        except subprocess.TimeoutExpired:
            process.kill()
            process.wait()
    if exit_code is None:
        exit_code = process.poll()
    log.write_bytes(data)

text = data.decode(errors="replace")
print(text[text.find("MOSA BareMetal"):])
for failure in ("devicetree.invalid", "inventory.invalid", "riscv64.trap", "Shutdown failed"):
    if failure in text:
        raise SystemExit(f"Nova validation found {failure}")
if not sent or "User has decided to exit out of shell." not in text or "Shutting down..." not in text:
    raise SystemExit("Nova did not complete shell shutdown")
if exit_code != 0:
    raise SystemExit(f"Nova QEMU poweroff failed with exit code {exit_code}")
