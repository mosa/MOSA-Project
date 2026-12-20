# Copyright (c) MOSA Project. Licensed under the New BSD License.

"""Verify a built x86 graphical CoolWorld disk image renders its desktop in QEMU.

Usage: python X86CoolWorldGraphicsSmoke.py QEMU IMAGE [--virtio]
Build IMAGE with -img -include Include and the selected graphics option.
"""

import json
import pathlib
import socket
import subprocess
import sys
import tempfile
import time


if len(sys.argv) not in (3, 4) or (len(sys.argv) == 4 and sys.argv[3] != "--virtio"):
    raise SystemExit(__doc__)

use_virtio = len(sys.argv) == 4
qemu, image = (pathlib.Path(arg).resolve(strict=True) for arg in sys.argv[1:3])
graphics_args = ["-device", "virtio-vga"] if use_virtio else ["-vga", "vmware"]
with tempfile.TemporaryDirectory(prefix="mosa-coolworld-graphics-") as temporary:
    directory = pathlib.Path(temporary)
    screen = directory / "screen.ppm"
    serial = directory / "serial.log"
    with socket.socket() as listener:
        listener.bind(("127.0.0.1", 0))
        port = listener.getsockname()[1]

    args = [str(qemu), "-L", str(qemu.parent), "-cpu", "qemu32,+sse4.1,abm,bmi1,bmi2,popcnt",
            "-smp", "2", "-m", "128"] + graphics_args + ["-drive", "file=" + str(image) + ",format=raw",
            "-snapshot", "-display", "none", "-serial", "file:" + str(serial),
            "-qmp", f"tcp:127.0.0.1:{port},server=on,wait=off", "-no-reboot", "-no-shutdown"]
    process = subprocess.Popen(args, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE)
    try:
        deadline = time.monotonic() + 90
        connection = None
        while time.monotonic() < deadline:
            if process.poll() is not None:
                raise RuntimeError("QEMU exited early: " + process.stderr.read().decode(errors="replace"))
            try:
                connection = socket.create_connection(("127.0.0.1", port), timeout=1)
                break
            except OSError:
                time.sleep(0.1)
        if connection is None:
            raise RuntimeError("Timed out connecting to QMP")

        with connection:
            connection.settimeout(10)
            stream = connection.makefile("rwb", buffering=0)
            json.loads(stream.readline())

            def execute(command, arguments=None):
                request = {"execute": command}
                if arguments is not None:
                    request["arguments"] = arguments
                stream.write((json.dumps(request) + "\n").encode())
                while True:
                    reply = json.loads(stream.readline())
                    if "error" in reply:
                        raise RuntimeError(str(reply["error"]))
                    if reply.get("event") == "SHUTDOWN":
                        raise RuntimeError("Guest shut down or reset: " + str(reply))
                    if "return" in reply:
                        return reply["return"]

            execute("qmp_capabilities")
            while time.monotonic() < deadline:
                if process.poll() is not None:
                    raise RuntimeError("QEMU exited before rendering the desktop")
                if serial.exists() and b"##KILL##" in serial.read_bytes():
                    raise RuntimeError("Guest reported a fatal error: " + serial.read_text(errors="replace"))
                execute("screendump", {"filename": str(screen)})
                data = screen.read_bytes()
                parts = data.split(b"\n", 3)
                if len(parts) == 4 and parts[:3] == [b"P6", b"1280 720", b"255"]:
                    pixels = parts[3]
                    if (len(pixels) == 1280 * 720 * 3 and pixels.count(b"\x4b\x00\x82") > 500000
                            and pixels.count(b"\xff\xff\xff") > 10000
                            and pixels.count(b"\x00\x00\xff") > 1000):
                        graphics = "VirtIO VGA" if use_virtio else "VMware SVGA"
                        print(f"x86 CoolWorld graphical desktop rendered successfully ({graphics})")
                        break
                time.sleep(1)
            else:
                output = serial.read_text(errors="replace") if serial.exists() else ""
                raise RuntimeError("Timed out waiting for the graphical desktop. Serial output:\n" + output)
    finally:
        process.terminate()
        try:
            process.wait(timeout=5)
        except subprocess.TimeoutExpired:
            process.kill()
            process.wait()
