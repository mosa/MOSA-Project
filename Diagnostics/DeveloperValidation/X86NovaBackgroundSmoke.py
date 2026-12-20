# Copyright (c) MOSA Project. Licensed under the New BSD License.

"""Verify Nova's x86 background against its packaged BMP in QEMU.

Usage: python X86NovaBackgroundSmoke.py QEMU IMAGE BACKGROUND_BMP [--expect-missing]
Build IMAGE with -vmware-svga -include NovaAssets -bootoptions serialdebug.
For --expect-missing, omit -include NovaAssets when building IMAGE.
"""

import json
from pathlib import Path
import socket
import struct
import subprocess
import sys
import tempfile
import time


if len(sys.argv) not in (4, 5) or (len(sys.argv) == 5 and sys.argv[4] != "--expect-missing"):
    raise SystemExit(__doc__)

expect_missing = len(sys.argv) == 5
qemu, image, bitmap = (Path(arg).resolve(strict=True) for arg in sys.argv[1:4])
bmp = bitmap.read_bytes()
if (len(bmp) < 54 or bmp[:2] != b"BM" or struct.unpack_from("<iiHHI", bmp, 18) != (1280, 720, 1, 24, 0)):
    raise RuntimeError("Invalid Nova background BMP")
source_offset = struct.unpack_from("<I", bmp, 10)[0]
if len(bmp) < source_offset + 1280 * 720 * 3:
    raise RuntimeError("Truncated Nova background BMP")

with tempfile.TemporaryDirectory(prefix="mosa-nova-background-") as temporary:
    directory = Path(temporary)
    screen = directory / "screen.ppm"
    serial = directory / "serial.log"
    with socket.socket() as listener:
        listener.bind(("127.0.0.1", 0))
        port = listener.getsockname()[1]
    command = [str(qemu), "-L", str(qemu.parent), "-cpu", "qemu32,+sse4.1,abm,bmi1,bmi2,popcnt",
               "-smp", "2", "-m", "128", "-vga", "vmware", "-drive", "file=" + str(image) + ",format=raw",
               "-snapshot", "-display", "none", "-serial", "file:" + str(serial),
               "-qmp", f"tcp:127.0.0.1:{port},server=on,wait=off", "-no-reboot", "-no-shutdown"]
    with subprocess.Popen(command, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE) as process:
        try:
            deadline = time.monotonic() + 120
            while time.monotonic() < deadline:
                output = serial.read_bytes() if serial.exists() else b""
                if expect_missing and b"Nova background NOVA.BMP is missing from the disk image." in output:
                    print("PASS: Nova reports a missing background")
                    sys.exit(0)
                if b"##KILL##" in output or b"*** HAL Abort ***" in output:
                    raise RuntimeError("Nova failed: " + output.decode(errors="replace"))
                if b"Nova desktop background displayed." in output:
                    if expect_missing:
                        raise RuntimeError("Nova displayed a background when the image should be missing")
                    break
                if process.poll() is not None:
                    raise RuntimeError("QEMU exited early: " + output.decode(errors="replace"))
                time.sleep(0.1)
            else:
                raise RuntimeError("Timed out waiting for Nova background: " + output.decode(errors="replace"))

            with socket.create_connection(("127.0.0.1", port), timeout=10) as connection:
                connection.settimeout(10)
                stream = connection.makefile("rwb", buffering=0)
                json.loads(stream.readline())
                for request in ({"execute": "qmp_capabilities"},
                                {"execute": "screendump", "arguments": {"filename": str(screen)}}):
                    stream.write((json.dumps(request) + "\n").encode())
                    while True:
                        reply = json.loads(stream.readline())
                        if "error" in reply:
                            raise RuntimeError(str(reply["error"]))
                        if "return" in reply:
                            break

            parts = screen.read_bytes().split(b"\n", 3)
            if len(parts) != 4 or parts[:3] != [b"P6", b"1280 720", b"255"] or len(parts[3]) != 1280 * 720 * 3:
                raise RuntimeError("Unexpected framebuffer capture")
            pixels = parts[3]
            row_size = 1280 * 3
            for y in range(720):
                source = source_offset + (719 - y) * row_size
                bgr = bmp[source:source + row_size]
                rgb = bytearray(row_size)
                rgb[0::3], rgb[1::3], rgb[2::3] = bgr[2::3], bgr[1::3], bgr[0::3]
                if pixels[y * row_size:(y + 1) * row_size] != rgb:
                    raise RuntimeError(f"Background pixel mismatch in row {y}")
            print("PASS: Nova x86 framebuffer matches the packaged background")
        finally:
            if process.poll() is None:
                process.terminate()
                try:
                    process.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    process.kill()
                    process.wait()
