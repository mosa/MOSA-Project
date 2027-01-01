#!/usr/bin/env python3
"""Boot a read-only RISC-V VirtIO block probe and verify the disk is unchanged."""

import hashlib
import pathlib
import select
import subprocess
import sys
import time

image = pathlib.Path(sys.argv[1])
disk = pathlib.Path(sys.argv[2])
log = pathlib.Path(sys.argv[3])
before = hashlib.sha256(disk.read_bytes()).hexdigest()
process = subprocess.Popen(
    [
        "qemu-system-riscv64", "-M", "virt", "-m", "128M", "-smp", "1",
        "-display", "none", "-serial", "stdio", "-no-reboot", "-kernel", str(image),
        "-global", "virtio-mmio.force-legacy=off",
        "-drive", f"if=none,id=mosa-data,format=raw,readonly=on,file={disk}",
        "-device", "virtio-blk-device,drive=mosa-data,bus=virtio-mmio-bus.0",
    ],
    stdin=subprocess.DEVNULL,
    stdout=subprocess.PIPE,
    stderr=subprocess.STDOUT,
)
data = bytearray()
deadline = time.monotonic() + 40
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
        if b"MOSA-RV64-BLOCK-PASS\n" in data or b"FAIL\n" in data:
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

after = hashlib.sha256(disk.read_bytes()).hexdigest()
text = data.decode(errors="replace")
print(text[text.find("MOSA BareMetal"):])
if before != after:
    raise SystemExit("Host disk changed during read-only guest validation")
required = ["MOSA-RV64-BLOCK-PASS", "controller.read value=1", "disk.online value=1", "partition.online value=1", "write.rejected value=1", "fat.contents value=1"]
if any(marker not in text for marker in required) or "FAIL" in text or "riscv64.trap" in text:
    raise SystemExit(1)
