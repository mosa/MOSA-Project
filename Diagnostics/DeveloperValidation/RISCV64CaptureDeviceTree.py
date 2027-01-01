#!/usr/bin/env python3
"""Capture the OpenSBI DTB recorded by a MOSA RISC-V boot image.

Usage: RISCV64CaptureDeviceTree.py <boot.elf> <boot.map> <output.dtb>
The map must contain the $RISCV64$BootInfo data symbol. QEMU and socat are required.
"""

import pathlib
import re
import socket
import struct
import subprocess
import sys
import tempfile
import time

if len(sys.argv) != 4:
    raise SystemExit("Usage: RISCV64CaptureDeviceTree.py <boot.elf> <boot.map> <output.dtb>")
image, map_file, output = map(pathlib.Path, sys.argv[1:])
map_text = map_file.read_text()
match = re.search(r"^([0-9A-Fa-f]{16})\s+[0-9A-Fa-f]+\s+[0-9A-Fa-f]+\s+Data\s+\$RISCV64\$BootInfo\s*$", map_text, re.MULTILINE)
if not match:
    raise SystemExit("The map does not contain the $RISCV64$BootInfo data symbol")
boot_info_address = int(match.group(1), 16)

with tempfile.TemporaryDirectory(prefix="mosa-riscv64-dtb-") as directory:
    monitor_path = pathlib.Path(directory) / "monitor.sock"
    process = subprocess.Popen([
        "qemu-system-riscv64", "-M", "virt", "-m", "128M", "-smp", "1",
        "-display", "none", "-serial", "null", "-no-reboot",
        "-monitor", f"unix:{monitor_path},server,nowait", "-kernel", str(image),
    ], stdout=subprocess.DEVNULL, stderr=subprocess.PIPE)
    try:
        deadline = time.monotonic() + 5
        while not monitor_path.exists() and time.monotonic() < deadline:
            if process.poll() is not None:
                raise RuntimeError(process.stderr.read().decode(errors="replace"))
            time.sleep(0.02)
        if not monitor_path.exists():
            raise RuntimeError("QEMU did not open its monitor socket")
        # Let OpenSBI enter the kernel and record its handoff arguments.
        time.sleep(0.15)

        def monitor(command):
            with socket.socket(socket.AF_UNIX, socket.SOCK_STREAM) as client:
                client.settimeout(5)
                client.connect(str(monitor_path))
                client.sendall(command.encode())
                client.shutdown(socket.SHUT_WR)
                chunks = []
                while True:
                    try:
                        chunk = client.recv(4096)
                    except socket.timeout:
                        break
                    if not chunk:
                        break
                    chunks.append(chunk)
                return b"".join(chunks).decode(errors="replace")

        def read_memory(address, size, name):
            path = pathlib.Path(directory) / name
            response = monitor(f"stop\npmemsave 0x{address:x} 0x{size:x} \"{path}\"\n")
            if not path.exists():
                raise RuntimeError(response)
            return path.read_bytes()

        boot_info = read_memory(boot_info_address, 40, "boot-info.bin")
        if len(boot_info) != 40:
            raise RuntimeError("Incomplete RISC-V boot-info capture")
        dtb_address = struct.unpack_from("<Q", boot_info, 8)[0]
        header = read_memory(dtb_address, 40, "dtb-header.bin")
        if header[:4] != b"\xd0\x0d\xfe\xed":
            raise RuntimeError("The recorded boot-info pointer does not reference a DTB")
        dtb_size = struct.unpack_from(">I", header, 4)[0]
        if dtb_size < 40 or dtb_size > 16 * 1024 * 1024:
            raise RuntimeError("Invalid DTB size in firmware header")
        dtb = read_memory(dtb_address, dtb_size, "firmware.dtb")
        if len(dtb) != dtb_size:
            raise RuntimeError("Incomplete DTB capture")
        output.write_bytes(dtb)
        print(f"Captured {dtb_size}-byte OpenSBI DTB from 0x{dtb_address:x} to {output}")
    finally:
        if process.poll() is None:
            process.terminate()
            try:
                process.wait(timeout=3)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait()
