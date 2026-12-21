# Copyright (c) MOSA Project. Licensed under the New BSD License.

"""Verify Nova's 1280x720 graphical-launcher wallpaper in QEMU.

Usage: python X86NovaWindowsWallpaperSmoke.py QEMU IMAGE NOVA.BMP [--smp-cores COUNT] [--virtio]
Build IMAGE with -video -video-width 1280 -video-height 720 -include NovaAssets
-bootoptions serialdebug,novaui=windows,wallpaper=nova. For SMP, include both
secondary-processors=1 and experimental-secondary-scheduler=1 in the boot options.
"""

import json
from pathlib import Path
import socket
import subprocess
import sys
import tempfile
import time


if len(sys.argv) < 4:
    raise SystemExit(__doc__)
qemu, image, bitmap = (Path(arg).resolve(strict=True) for arg in sys.argv[1:4])
options = sys.argv[4:]
smp_cores = 1
use_virtio = False
while options:
    option = options.pop(0)
    if option == "--smp-cores" and options:
        smp_cores = int(options.pop(0))
        if smp_cores < 1:
            raise SystemExit("--smp-cores must be at least 1")
    elif option == "--virtio":
        use_virtio = True
    else:
        raise SystemExit(__doc__)
bmp = bitmap.read_bytes()
if len(bmp) < 54 or bmp[:2] != b"BM":
    raise RuntimeError("Invalid Nova bitmap")
offset = int.from_bytes(bmp[10:14], "little")
if len(bmp) < offset + 1280 * 720 * 3:
    raise RuntimeError("Truncated Nova bitmap")

with tempfile.TemporaryDirectory(prefix="mosa-nova-wallpaper-") as temporary:
    directory = Path(temporary)
    screen = directory / "screen.ppm"
    serial = directory / "serial.log"
    with socket.socket() as listener:
        listener.bind(("127.0.0.1", 0))
        port = listener.getsockname()[1]
    graphics = ["-device", "virtio-vga"] if use_virtio else ["-vga", "std"]
    command = [str(qemu), "-L", str(qemu.parent), "-cpu", "qemu32,+sse4.1,abm,bmi1,bmi2,popcnt",
               "-m", "256", "-smp", f"cores={smp_cores}", *graphics, "-drive", "file=" + str(image) + ",format=raw",
               "-snapshot", "-display", "none", "-serial", "file:" + str(serial),
               "-qmp", f"tcp:127.0.0.1:{port},server=on,wait=off", "-no-reboot", "-no-shutdown"]
    with subprocess.Popen(command, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE) as process:
        try:
            deadline = time.monotonic() + 120
            while time.monotonic() < deadline:
                output = serial.read_bytes() if serial.exists() else b""
                if b"##KILL##" in output or b"*** HAL Abort ***" in output:
                    raise RuntimeError("Nova failed: " + output.decode(errors="replace"))
                if b"Nova Windows startup: Starting desktop..." in output:
                    break
                if process.poll() is not None:
                    raise RuntimeError("QEMU exited early: " + process.stderr.read().decode(errors="replace"))
                time.sleep(0.1)
            else:
                raise RuntimeError("Timed out waiting for Nova: " + output.decode(errors="replace"))
            with socket.create_connection(("127.0.0.1", port), timeout=10) as connection:
                connection.settimeout(10)
                stream = connection.makefile("rwb", buffering=0)
                json.loads(stream.readline())

                def request(message):
                    stream.write((json.dumps(message) + "\n").encode())
                    while True:
                        reply = json.loads(stream.readline())
                        if "error" in reply:
                            raise RuntimeError(str(reply["error"]))
                        if "return" in reply:
                            return

                request({"execute": "qmp_capabilities"})
                request({"execute": "screendump", "arguments": {"filename": str(screen)}})
                parts = screen.read_bytes().split(b"\n", 3)
                if len(parts) != 4 or parts[:3] != [b"P6", b"1280 720", b"255"]:
                    raise RuntimeError("Unexpected startup framebuffer capture")
                progress = parts[3]
                point = (64 * 1280 + 20) * 3
                if progress[point:point + 3] != bytes((85, 255, 85)):
                    raise RuntimeError("Nova did not present a visible startup progress bar")
                if b"Nova Windows desktop started." in serial.read_bytes():
                    raise RuntimeError("Startup progress was not captured before the desktop was ready")
                deadline = time.monotonic() + 120
                while True:
                    request({"execute": "screendump", "arguments": {"filename": str(screen)}})
                    parts = screen.read_bytes().split(b"\n", 3)
                    if len(parts) != 4 or parts[:3] != [b"P6", b"1280 720", b"255"]:
                        raise RuntimeError("Unexpected framebuffer capture")
                    pixels = parts[3]
                    points = ((900, 20), (1000, 100), (1200, 350), (1000, 650))
                    matches = True
                    for x, y in points:
                        source = offset + ((719 - y) * 1280 + x) * 3
                        expected = bytes((bmp[source + 2], bmp[source + 1], bmp[source]))
                        actual = pixels[(y * 1280 + x) * 3:(y * 1280 + x) * 3 + 3]
                        if actual != expected:
                            matches = False
                            break
                    if matches:
                        break
                    if time.monotonic() >= deadline:
                        output = serial.read_bytes().decode(errors="replace")
                        raise RuntimeError(f"Wallpaper pixel mismatch at ({x}, {y}): {actual!r} != {expected!r}\n{output[-6000:]}")
                    time.sleep(0.2)
                output = serial.read_bytes()
                if smp_cores > 1:
                    expected_online = f"x86.AP: online (parked): {smp_cores - 1}".encode()
                    expected_os_count = f"OS CPUs: {smp_cores} online".encode()
                    if expected_online not in output or expected_os_count not in output or b"x86.AP: experimental scheduler enabled" not in output:
                        raise RuntimeError("Nova did not start every requested scheduler processor")
                stages = [output.find(b"Nova Windows startup: " + stage) for stage in
                          (b"Starting desktop...", b"Loading wallpaper...", b"Drawing wallpaper...", b"Creating windows...")]
                if any(position < 0 for position in stages) or stages != sorted(stages):
                    raise RuntimeError("Nova did not report the startup stages in order")
                print("PASS: Nova presents visible startup progress before its 1280x720 wallpaper desktop")
        finally:
            if process.poll() is None:
                process.terminate()
                try:
                    process.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    process.kill()
                    process.wait()
